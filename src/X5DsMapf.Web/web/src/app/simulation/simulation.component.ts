import {
  ChangeDetectionStrategy, Component, ElementRef, OnDestroy, OnInit, computed, effect, inject, signal, viewChild
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SimulationApiService } from './simulation-api.service';
import {
  CellModel, OrderSummaryModel, SceneData, ShelfModel, SimulationMetricsModel,
  SimulationOptimizeResponseModel, SimulationPresetModel, SimulationRunRequestModel,
  SimulationRunResponseModel, SimulationTickModel, SkuModel, TopologyModel
} from './simulation.models';
import {
  buildEffectBreakdown, buildProductRows, buildRouteSteps, exportMovesCsv, exportPlanogramCsv,
  exportRoutesCsv, ProductRow, RouteStepView
} from './simulation-views';
import { injectI18n } from '../shared/i18n/inject-i18n';
import { formatNumber } from '../shared/i18n/format.util';
import { SIMULATION_SCOPES } from './simulation.scopes';
import { AlertsService } from '../shared/alerts/alerts.service';
import { serverErrorMessage } from '../shared/core/server-error.util';
import type { DarkstoreScene3D } from './simulation-3d';

/** Метрики для дашборда: «До/После» в сравнении, иначе метрики прогона */
interface MetricsView {
  before: SimulationMetricsModel;
  after: SimulationMetricsModel;
  improvement: number;
}

/** Цвета зон температурной цепочки (спец. simulation, 2.1) — на canvas, не в CSS */
const ZONE_COLORS = ['#f59e0b', '#3b82f6', '#06b6d4'];
const ZONE_BORDERS = ['#b45309', '#1d4ed8', '#0e7490'];

/** Цвета пикеров по состоянию: стоит, идёт, выбирает, упаковывает */
const ACTIVITY_COLORS = ['#9ca3af', '#22c55e', '#eab308', '#a855f7'];

/** Кадров хвоста тропы, которые рисуем за пикером */
const TRAIL_FRAMES = 40;

/** Инструменты конструктора: стеллаж кликом, упаковка переносится отдельно */
type EditTool = 'shelf' | 'packing';

/**
 * Симулятор даркстора (спец. simulation, 8): публичный демо-раздел — сцена Canvas
 * сверху (сетка, стеллажи зон, пикеры, тепловая карта, тропы), панель управления
 * сменой, дашборд метрик «До/После» и конструктор топологии кликом.
 *
 * Смена играется кадрово: тред с сервера прорежен до ~6000 кадров, проигрыватель
 * тянет его с ускорением ×1–×60
 */
@Component({
  selector: 'app-simulation',
  imports: [FormsModule],
  templateUrl: './simulation.component.html',
  styleUrl: './simulation.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SimulationComponent implements OnInit, OnDestroy {
  protected readonly i18n = injectI18n(...SIMULATION_SCOPES);
  private readonly api = inject(SimulationApiService);
  private readonly alerts = inject(AlertsService);

  private readonly canvas = viewChild<ElementRef<HTMLCanvasElement>>('scene');
  private readonly threeHost = viewChild<ElementRef<HTMLDivElement>>('threeHost');

  // ── Вид: 2D-сцена или 3D-зал на Three.js ──

  /** 3D — витрина по умолчанию; 2D — запасной вид и режим конструктора */
  readonly viewMode = signal<'2d' | '3d'>('3d');

  /** Состояние 3D-сцены: idle — не запускалась, loading, ready, failed — WebGL нет, живём на 2D */
  readonly threeState = signal<'idle' | 'loading' | 'ready' | 'failed'>('idle');

  private three: DarkstoreScene3D | null = null;
  private threeLoading = false;
  private destroyed = false;

  // ── Настройки смены ──

  readonly presets = signal<SimulationPresetModel[]>([]);
  readonly presetId = signal('express');
  readonly pickers = signal(4);
  readonly orders = signal(40);
  readonly seed = signal(42);
  readonly rushHour = signal(false);

  /** Доля заказов «впрок»: -1 — по пресету (спец. simulation, 3.2) */
  readonly stockupShare = signal(-1);

  /** Числовые параметры смены изменены с прошлого прогона — нужен пересчёт */
  readonly paramsDirty = signal(false);

  /** Кадров треда в секунду проигрывателя */
  readonly speed = signal(12);

  // ── Состояние проигрывателя и сцены ──

  readonly busy = signal(false);
  readonly playing = signal(false);
  readonly frame = signal(0);
  readonly runResult = signal<SimulationRunResponseModel | null>(null);
  readonly optimizeResult = signal<SimulationOptimizeResponseModel | null>(null);

  /**
   * Базовая линия «Твой зал против исходного» (tz-constructor-compare): метрики прогона
   * ИСХОДНОГО пресета, captured в момент входа в режим правки зала. «После» — текущий
   * runResult (прогон с правками). Сбрасывается при смене пресета/параметров и при «Сбросить правки»
   */
  readonly baselineMetrics = signal<SimulationMetricsModel | null>(null);
  /** Прошёл ли прогон с правками конструктора: плашка сравнения показывается только после
   *  реального прогона, а не в момент расстановки стеллажей (иначе было бы «69,1 → 69,1, 0%») */
  readonly layoutRunDone = signal(false);

  /** ИИ-объяснение результата оптимизации — абзац живым языком; грузится отдельным
   *  запросом после Optimize, витрину «До/После» не блокирует (product/hypotheses H8) */
  readonly explanation = signal<string | null>(null);

  /** 'run' — обычная смена; 'compare' — сравнение «До/После» после оптимизации */
  readonly mode = signal<'run' | 'compare'>('run');

  /** 'before' — тред исходной выкладки; 'after' — тред оптимизированной */
  readonly phase = signal<'before' | 'after'>('before');

  readonly showHeatmap = signal(true);
  readonly showTrails = signal(true);
  readonly editMode = signal(false);
  readonly editTool = signal<EditTool>('shelf');
  /** Ширина горки-стеллажа в клетках (высота всегда 2) — размер ставим целью, а не по 1 клетке */
  readonly editShelfWidth = signal(8);
  /** Клетка под курсором для призрака-превью; не сигнал — перерисовка императивная (draw на смену клетки) */
  private hoverCell: { x: number; y: number } | null = null;

  /** Топология, отредактированная конструктором; null — как приш с сервера */
  private editedTopology: TopologyModel | null = null;
  readonly topologyDirty = signal(false);

  // ── Внутреннее ──

  private animationId: number | null = null;
  private lastFrameTime = 0;

  /** Данные текущей сцены: «До» — runResult, «После» — optimizeResult */
  protected readonly scene = computed<SceneData | null>(() => {
    const optimize = this.optimizeResult();
    if (this.mode() === 'compare' && optimize != null && this.phase() === 'after') {
      return {
        topology: optimize.optimizedTopology,
        trace: optimize.traceAfter,
        heatmap: optimize.heatmapAfter
      };
    }

    const run = this.runResult();
    return run == null ? null : { topology: run.topology, trace: run.trace, heatmap: run.heatmap };
  });

  protected readonly metrics = computed<MetricsView | null>(() => {
    const optimize = this.optimizeResult();
    if (this.mode() === 'compare' && optimize != null) {
      return {
        before: optimize.before,
        after: optimize.after,
        improvement: optimize.distanceImprovementPercent
      };
    }

    const run = this.runResult();
    return run == null ? null : { before: run.metrics, after: run.metrics, improvement: 0 };
  });

  /**
   * «Твой зал против исходного» (product/tz-constructor-compare.md): базовая линия (исходный
   * пресет) против текущего прогона с правками конструктора. Плашка видна только когда есть
   * базовая линия, был прогон с правками (layoutRunDone) и мы НЕ в сравнении оптимизации
   */
  protected readonly layoutDelta = computed(() => {
    const base = this.baselineMetrics();
    const run = this.runResult();
    if (base == null || run == null || !this.layoutRunDone() || this.optimizeResult() != null) return null;

    const before = base.averageDistanceMeters;
    const after = run.metrics.averageDistanceMeters;
    if (before <= 0) return null;

    const deltaPct = (after - before) / before * 100;
    // Км за смену у сборщика: Δ пробег на заказ × заказов в час × 8 ч — тот же пересчёт, что на главной
    const rate = run.metrics.ordersPerPickerHour || base.ordersPerPickerHour || 0;
    const kmPerShift = (after - before) * rate * 8 / 1000;

    return {
      beforeDistance: before,
      afterDistance: after,
      deltaPct,
      deltaAbs: Math.abs(deltaPct),
      worse: deltaPct > 0.05,
      better: deltaPct < -0.05,
      beforeCongestion: base.congestionDelayPercent,
      afterCongestion: run.metrics.congestionDelayPercent,
      kmPerShift,
      kmAbs: Math.abs(kmPerShift),
      kmPlus: kmPerShift >= 0
    };
  });

  /** Всего кадров в текущей сцене — для скраббера проигрывателя */
  protected readonly totalFrames = computed(() => this.scene()?.trace.length ?? 0);

  // ── Вьюхи продукта (specs/product.md, 4): вкладки правой панели ──

  /** Вкладка правой панели: обзор (метрики+эффект) / раскладка / товары / маршруты */
  readonly panelTab = signal<'overview' | 'planogram' | 'products' | 'routes'>('overview');

  /** Заказ, выбранный во вкладке «Маршруты» */
  readonly selectedOrderNum = signal<number | null>(null);

  /** Каталог текущего прогона (у всех фаз общий) */
  protected readonly catalog = computed<SkuModel[]>(
    () => this.optimizeResult()?.catalog ?? this.runResult()?.catalog ?? []
  );

  /** Раскладка текущей фазы: «До» — прогон, «После» — оптимизация */
  protected readonly viewTopology = computed<TopologyModel | null>(() => {
    const opt = this.optimizeResult();
    if (this.mode() === 'compare' && opt != null && this.phase() === 'after') return opt.optimizedTopology;
    return this.runResult()?.topology ?? null;
  });

  /** Раскладка другой фазы — для пометки «переехал» у товаров */
  protected readonly compareTopology = computed<TopologyModel | null>(() => {
    const opt = this.optimizeResult();
    if (this.mode() === 'compare' && opt != null) {
      return this.phase() === 'after' ? this.runResult()?.topology ?? null : opt.optimizedTopology;
    }
    return null;
  });

  /** Строки списка продуктов (вкладка «Товары») */
  protected readonly productRows = computed<ProductRow[]>(() => {
    const topo = this.viewTopology();
    if (topo == null) return [];
    return buildProductRows(this.catalog(), topo, this.compareTopology(), topo.packingCells[0] ?? null);
  });

  /** Заказы текущей фазы */
  protected readonly phaseOrders = computed<OrderSummaryModel[]>(() => {
    const opt = this.optimizeResult();
    if (this.mode() === 'compare' && opt != null && this.phase() === 'after') return opt.ordersAfter ?? [];
    return this.runResult()?.orders ?? [];
  });

  /** Выбранный заказ (или первый в потоке) */
  protected readonly selectedOrder = computed<OrderSummaryModel | null>(() => {
    const orders = this.phaseOrders();
    if (orders.length === 0) return null;
    const num = this.selectedOrderNum();
    return orders.find(o => o.number === num) ?? orders[0];
  });

  /** Шаги маршрута выбранного заказа (вкладка «Маршруты») */
  protected readonly routeSteps = computed<RouteStepView[]>(() => {
    const order = this.selectedOrder();
    if (order == null) return [];
    return buildRouteSteps(order, this.catalog(), this.viewTopology()?.packingCells[0] ?? null);
  });

  /** Эффект: пробег → секунды → пропускная способность (вкладка «Обзор») */
  protected readonly effectBreakdown = computed(() => {
    const m = this.metrics();
    if (m == null) return null;
    return buildEffectBreakdown(
      m.before.averageDistanceMeters, m.after.averageDistanceMeters,
      m.before.averagePickTimeSeconds, m.after.averagePickTimeSeconds
    );
  });

  /** Сводка «за счёт чего» от сервера (режим сравнения) */
  protected readonly optSummary = computed(() => this.optimizeResult()?.summary ?? null);

  // ── Экспорт (specs/product.md, 4.5) ──

  protected exportPlanogram(): void {
    const topo = this.viewTopology();
    if (topo == null) return;
    this.downloadCsv(`planogram-${this.presetId()}.csv`, exportPlanogramCsv(topo, this.catalog()));
  }

  protected exportMoves(): void {
    const before = this.runResult()?.topology;
    const after = this.optimizeResult()?.optimizedTopology;
    if (before == null || after == null) return;
    this.downloadCsv('moves.csv', exportMovesCsv(before, after, this.catalog()));
  }

  protected exportRoutes(): void {
    const order = this.selectedOrder();
    if (order == null) return;
    this.downloadCsv(`routes-order-${order.number}.csv`, exportRoutesCsv(order, this.catalog()));
  }

  private downloadCsv(filename: string, content: string): void {
    // BOM — чтобы Excel открыл UTF-8 CSV с кириллицей без кракозябр
    const blob = new Blob(['\uFEFF' + content], { type: 'text/csv;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    a.click();
    URL.revokeObjectURL(url);
  }

  /** Подпись текущего шага витрины: ключи только литералы (типы i18n) */
  protected showcaseCaption(): string {
    switch (this.showcaseStep()) {
      case 0: return this.i18n.t('simulation.showcase.step0');
      case 1: return this.i18n.t('simulation.showcase.step1');
      case 2: return this.i18n.t('simulation.showcase.step2');
      case 3: return this.i18n.t('simulation.showcase.step3');
      case 4: return this.i18n.t('simulation.showcase.step4');
      default: return '';
    }
  }

  constructor() {
    // перерисовка 2D-сцены на кадре и настройках; цикл проигрывателя рисует сама
    effect(() => {
      this.frame();
      this.scene();
      this.showHeatmap();
      this.showTrails();
      this.editMode();
      this.draw();
    });

    // 3D: жизненный цикл сцены — запуск по переходу в режим, стоп в 2D
    effect(() => {
      const mode = this.viewMode();
      const state = this.threeState();
      if (mode !== '3d') {
        this.three?.stop();
        return;
      }

      if (state === 'idle') {
        void this.ensureThree();
      } else if (state === 'ready') {
        this.three?.start();
      }
    });

    // 3D: данные сцены (смена фазы «До/После», пресета, правки конструктора)
    effect(() => {
      const scene = this.scene();
      if (scene != null && this.three != null) this.three.setData(scene);
    });

    // 3D: кадр проигрывателя — пикеры едут по треду
    effect(() => {
      const frame = this.frame();
      this.three?.setFrame(frame);
    });

    // конструктор правит топологию кликами по 2D-сцене — в 3D он не работает
    effect(() => {
      if (this.editMode()) this.viewMode.set('2d');
    });
  }

  /**
   * Ленивая инициализация 3D-сцены: three.js грузится `import()` (в initial не
   * попадает), сцена создаётся в контейнере-хосте. В jsdom контейнер без размера —
   * сцена не стартует, раздел остаётся на 2D; нет WebGL — fallback на 2D
   */
  private async ensureThree(): Promise<void> {
    if (this.three != null || this.threeLoading || this.threeState() !== 'idle' || this.destroyed) return;

    const host = this.threeHost()?.nativeElement;
    if (host == null || host.clientWidth === 0) return;

    this.threeLoading = true;
    this.threeState.set('loading');
    try {
      const { DarkstoreScene3D } = await import('./simulation-3d');
      if (this.destroyed) return;

      this.three = new DarkstoreScene3D(host);
      this.threeState.set('ready');

      const scene = this.scene();
      if (scene != null) this.three.setData(scene);
      this.three.setFrame(this.frame());
      if (this.viewMode() === '3d') this.three.start();
    } catch {
      this.three = null;
      this.threeState.set('failed');
    } finally {
      this.threeLoading = false;
    }
  }

  async ngOnInit(): Promise<void> {
    try {
      this.presets.set(await this.api.presets());
    } catch (error) {
      this.alerts.push('danger', serverErrorMessage(error, this.i18n, this.i18n.t('simulation.error.load')));
    }

    await this.runShift();
  }

  ngOnDestroy(): void {
    this.destroyed = true;
    this.stopAnimation();
    this.three?.dispose();
    this.three = null;
  }

  // ── Команды ──

  private requestOf(): SimulationRunRequestModel {
    return {
      presetId: this.presetId(),
      topology: this.editedTopology,
      pickerCount: this.pickers(),
      orders: this.orders(),
      seed: this.seed(),
      rushHourFactor: this.rushHour() ? 3 : 1,
      stockupShare: this.stockupShare()
    };
  }

  /** Запустить смену; «час пик» — всплеск потока заказов ×3 (спец. simulation, 3.2) */
  async runShift(): Promise<void> {
    this.stop();
    this.busy.set(true);
    try {
      const result = await this.api.run(this.requestOf());
      this.runResult.set(result);
      // прогон с правками конструктора «зачтён»: плашка «Твой зал против исходного»
      // сверяет runResult с baselineMetrics (исходный пресет). Без правок флаг false
      this.layoutRunDone.set(this.editedTopology != null);
      this.optimizeResult.set(null);
      this.paramsDirty.set(false);
      this.mode.set('run');
      // прогон — «коммит» правок конструктора: выходим из edit-режима, иначе draw()
      // останется в edit-ветке (editedTopology != null) и покажет зал с пустыми
      // trace/heatmap — метрики будут, а пикеров/троп/карты нет (баг жюри-прогона)
      this.editMode.set(false);
      this.phase.set('before');
      this.frame.set(0);
      this.playing.set(true);
      this.startAnimation();
    } catch (error) {
      this.alerts.push('danger', serverErrorMessage(error, this.i18n, this.i18n.t('simulation.error.run')));
    } finally {
      this.busy.set(false);
    }
  }

  // ── Обработчики сценария ──
  //
  // Дискретные переключатели (пресет, час пик, тип корзин) пересчитывают смену
  // сразу — иначе «переключил пресет, а карта та же» (жалоба из продуктового
  // ресёрча, specs/product.md F11). Числовые поля (пикеры/заказы/семя) только
  // помечают параметры устаревшими: пересчёт — по кнопке, без рерана на каждый
  // клик по стрелке number-инпута

  /**
   * Включение режима правки зала: до первой правки (editedTopology == null) фиксируем
   * базовую линию — метрики прогона ИСХОДНОГО пресета — для плашки «Твой зал против
   * исходного» (tz-constructor-compare). Если правка уже идёт, базовую не переснимаем
   */
  protected onEditModeToggle(on: boolean): void {
    if (on && this.editedTopology == null && this.runResult() != null) {
      this.baselineMetrics.set(this.runResult()!.metrics);
    }
    this.editMode.set(on);
  }

  /** Смена пресета: другой зал — карта обязана перестроиться; правки конструктора
   *  сброшены (иначе старая кастомная топология перебила бы новый пресет) */
  async onPresetChange(id: string): Promise<void> {
    this.presetId.set(id);
    this.editedTopology = null;
    this.topologyDirty.set(false);
    await this.applyScenarioChange();
  }

  /** Час пик: меняется плотность потока — пересчитываем */
  async onRushChange(on: boolean): Promise<void> {
    this.rushHour.set(on);
    await this.applyScenarioChange();
  }

  /** Сброс сравнения и пересчёт смены после изменения сценария */
  private async applyScenarioChange(): Promise<void> {
    this.optimizeResult.set(null);
    this.paramsDirty.set(false);
    // сценарий сменился — базовая линия «исходный пресет» больше не сравнима (сравнивать не с чем)
    this.baselineMetrics.set(null);
    this.layoutRunDone.set(false);
    await this.runShift();
  }

  /** Числовой параметр сменён — подсветим кнопку пересчёта */
  onParamInput(): void {
    this.paramsDirty.set(true);
    // параметры (пикеры/заказы/семя) изменились — базовая линия больше не сравнима
    // («до» должен быть прогон ИСХОДНОГО пресета на ТЕХ ЖЕ параметрах), плашку снимаем
    this.baselineMetrics.set(null);
    this.layoutRunDone.set(false);
  }

  /** 🎲: новое семя — другой поток заказов, пересчёт сразу (жалоба «всегда одно и то же видео») */
  randomizeSeed(): void {
    this.seed.set(1 + Math.floor(Math.random() * 99_999));
    void this.applyScenarioChange();
  }

  async runRushHour(): Promise<void> {
    this.rushHour.set(true);
    await this.runShift();
  }

  /**
   * Оптимизировать выкладку: сервер считает «До» и «После» на одном потоке заказов
   * и отдаёт оптимизированную раскладку с тредом «После» (спец. simulation, 6)
   */
  async optimizeLayout(): Promise<void> {
    this.stop();
    this.busy.set(true);
    try {
      const result = await this.api.optimize(this.requestOf());
      this.optimizeResult.set(result);
      this.mode.set('compare');
      // оптимизация — тоже «коммит» правок: выходим из edit-режима, иначе «После»
      // покажет edit-ветку без тредов/тепловой карты вместо оптимизированного зала
      this.editMode.set(false);
      this.phase.set('after');
      // эффект оптимизации должен быть виден сразу: открываем «Обзор» с разбором
      // «как получен результат» и дельтами метрик До/После
      this.panelTab.set('overview');
      this.frame.set(0);
      this.playing.set(true);
      this.startAnimation();
      // ИИ-абзац «что переставили и почему пробег упал» — отдельным запросом, витрину не ждём
      void this.loadExplanation(result);
    } catch (error) {
      this.alerts.push('danger', serverErrorMessage(error, this.i18n, this.i18n.t('simulation.error.run')));
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * ИИ-объяснение результата: шлём на сервер те же числа, что вернул Optimize (он не
   * пересчитывает смену, а переводит их в абзац). Ошибка/сеть не роняют витрину —
   * объяснение украшение, без него «До/После» и так работает
   */
  private async loadExplanation(result: SimulationOptimizeResponseModel): Promise<void> {
    this.explanation.set(null);
    try {
      const resp = await this.api.explain({
        before: result.before,
        after: result.after,
        summary: result.summary,
        distanceImprovementPercent: result.distanceImprovementPercent
      });
      this.explanation.set(resp.explanation || null);
    } catch {
      this.explanation.set(null);
    }
  }

  /** Смотреть «До» или «После» в режиме сравнения */
  setPhase(phase: 'before' | 'after'): void {
    this.phase.set(phase);
    this.frame.set(0);
    this.playing.set(true);
    this.startAnimation();
  }

  togglePlay(): void {
    if (this.playing()) {
      this.stopAnimation();
      this.playing.set(false);
    } else {
      this.playing.set(true);
      this.startAnimation();
    }
  }

  /** Перемотка треда скраббером проигрывателя */
  seekTo(frame: number): void {
    const trace = this.scene()?.trace ?? [];
    if (trace.length === 0) return;
    this.frame.set(Math.max(0, Math.min(Math.round(frame), trace.length - 1)));
  }

  /** Вернуть чистую топологию пресета — правки конструктора сбрасываются. Повторно
   *  прогоняем смену на исходной планировке, чтобы метрики вернуться к базовой линии
   *  (критерий приёмки: «Сбросить правки» — плашка исчезает, метрики снова исходные) */
  async resetTopology(): Promise<void> {
    this.editedTopology = null;
    this.topologyDirty.set(false);
    this.baselineMetrics.set(null);
    this.layoutRunDone.set(false);
    await this.runShift();
  }

  // ── Витрина: сценарий для жюри ──

  /** Шаг витрины: null — выключена, 0..4 — пять шагов истории */
  readonly showcaseStep = signal<number | null>(null);

  /** Тип корзин выбран вручную; null — «авто» (доля по пресету) */
  readonly orderProfile = signal<number | null>(null);

  private static readonly ShowcaseSteps = 5;

  /** Запустить витрину: чистая смена, тепловая карта, первый шаг истории */
  async startShowcase(): Promise<void> {
    this.showcaseStep.set(null);
    this.rushHour.set(false);
    this.orderProfile.set(null);
    this.stockupShare.set(-1);
    this.optimizeResult.set(null);
    // витрина — «чистая смена»: правки конструктора сброшены, тур идёт на пресете
    // (иначе стеллаж, поставленный до тура, переживал его запуск — фидбек жюри)
    this.editedTopology = null;
    this.topologyDirty.set(false);
    this.mode.set('run');
    this.phase.set('before');
    this.showHeatmap.set(true);
    this.showTrails.set(true);
    await this.runShift();
    this.showcaseStep.set(0);
  }

  /** Следующий шаг витрины; действия шагов — час пик и оптимизация */
  async nextShowcaseStep(): Promise<void> {
    const step = this.showcaseStep();
    if (step == null) return;

    if (step + 1 >= SimulationComponent.ShowcaseSteps) {
      this.showcaseStep.set(null);
      return;
    }

    const next = step + 1;
    this.showcaseStep.set(next);

    switch (next) {
      case 2:
        // час пик ×3: тот же зал, но заказы сыплются втрое чаще
        this.rushHour.set(true);
        await this.runShift();
        break;
      case 3:
        // оптимизатор переставляет товары — «До/После» на том же потоке
        await this.optimizeLayout();
        break;
      default:
        break;
    }
  }

  skipShowcase(): void {
    this.showcaseStep.set(null);
  }

  /** Выбрать тип корзин вручную: -1 — авто (пресет), 0 / 0.35 / 1 — экспресс / микс / впрок */
  setOrderProfile(share: number): void {
    this.orderProfile.set(share);
    this.stockupShare.set(share);
    void this.applyScenarioChange();
  }

  // ── Для шаблона ──

  /** Числа метрик — формат по языку интерфейса (спец. home, «даты и числа») */
  protected format(value: number): string {
    return formatNumber(this.i18n.lang(), value, { maximumFractionDigits: 1 });
  }

  protected improvementText(): string {
    const improvement = this.metrics()?.improvement ?? 0;
    return this.format(Math.abs(improvement));
  }

  /** Стрелка «до → после»: когда значения не изменились (21 → 21), нейтральное «=»
   *  вместо зелёной стрелки — зелёная стрелка там, где ничего не поменялось, сбивает с толку */
  protected cardArrow(before: number, after: number): string {
    return this.format(before) === this.format(after) ? '=' : '→';
  }

  /** Описание выбранного пресета — жюри должно понимать, что за зал перед ним */
  protected readonly presetDescription = computed(() => {
    const preset = this.presets().find(x => x.id === this.presetId());
    return preset?.description ?? '';
  });

  // ── Хелперы вьюх продукта ──

  /** Цвет температурной зоны — те же тона, что на 2D-сцене и 3D-зале */
  protected zoneColor(zone: number): string {
    return ZONE_COLORS[zone] ?? ZONE_COLORS[0];
  }

  /** Название SKU по id (для подсказок планограммы и маршрутов) */
  protected skuName(skuId: string | null): string {
    if (skuId == null) return '';
    return this.catalog().find(s => s.id === skuId)?.name ?? skuId;
  }

  /** SKU, переехавшие между фазами — подсветка в планограмме и пометка в товарах */
  protected readonly movedSkuIds = computed<ReadonlySet<string>>(
    () => new Set(this.productRows().filter(r => r.moved).map(r => r.skuId))
  );

  /**
   * Топ-10 самых популярных из переехавших — кольца в «После» рисуем только у них.
   * Все 141 переезд подсвечивать — шум вместо истории (фидбек жюри): цепляем взгляд
   * за ходовые товары, которые переехали ближе к упаковке
   */
  protected readonly highlightedMovedSkuIds = computed<ReadonlySet<string>>(
    // productRows отсортированы по популярности по убыванию — берём топ-10 среди переехавших
    () => new Set(this.productRows().filter(r => r.moved).slice(0, 10).map(r => r.skuId))
  );

  /** Номера заказов текущей фазы — для селекта маршрутов */
  protected readonly orderNumbers = computed<number[]>(() => this.phaseOrders().map(o => o.number));

  protected selectOrder(num: string): void {
    this.selectedOrderNum.set(num === '' ? null : +num);
  }

  private stop(): void {
    this.stopAnimation();
    this.playing.set(false);
  }

  // ── Проигрыватель ──

  private startAnimation(): void {
    if (this.animationId != null) return;
    // в jsdom (и в SSR) кадрового цикла нет — проигрыватель просто доводит кадр до конца
    if (typeof requestAnimationFrame !== 'function') {
      const trace = this.scene()?.trace ?? [];
      if (trace.length > 0) this.frame.set(trace.length - 1);
      this.playing.set(false);
      return;
    }

    this.lastFrameTime = performance.now();

    const loop = (time: number) => {
      // время rAF может оказаться раньше performance.now() на старте цикла:
      // отрицательный delta тянул frame в минус, и trace[-1] ронял 3D-сцену
      const delta = Math.max(0, (time - this.lastFrameTime) / 1000);
      this.lastFrameTime = time;

      const trace = this.scene()?.trace ?? [];
      if (trace.length > 0) {
        const next = Math.max(0, this.frame() + this.speed() * delta);
        if (next >= trace.length - 1) {
          this.frame.set(trace.length - 1);
          this.playing.set(false);
          this.animationId = null;
          return;
        }

        this.frame.set(next);
      }

      this.animationId = requestAnimationFrame(loop);
    };

    this.animationId = requestAnimationFrame(loop);
  }

  private stopAnimation(): void {
    if (this.animationId != null) {
      cancelAnimationFrame(this.animationId);
      this.animationId = null;
    }
  }

  // ── Позиционирование тултипов-подсказок ──

  private lastHelp: HTMLElement | null = null;

  /**
   * Делегирование с .sim-page (mouseover/focusin): при наведении или фокусе на «?»
   * ставим тултипу координаты с зажимом внутри панели. Без этого 240px тултип в
   * 280px-рейле по центру вылезал за край и прятался за сайдбаром (жалоба пользователя)
   */
  protected onHelpOver(event: Event): void {
    const help = (event.target as HTMLElement | null)?.closest?.('.sim-help') as HTMLElement | null ?? null;
    if (help === this.lastHelp) return;
    this.lastHelp = help;
    if (help != null) this.positionTip(help);
  }

  private positionTip(help: HTMLElement): void {
    const tip = help.querySelector<HTMLElement>('.sim-help-tip');
    if (tip == null) return;

    const hr = help.getBoundingClientRect();
    const tw = tip.offsetWidth || 240;
    const th = tip.offsetHeight || 120;
    const gap = 8;
    const pad = 8;

    // по умолчанию — под кнопкой, по центру по горизонтали
    let left = hr.left + hr.width / 2 - tw / 2;
    let top = hr.bottom + gap;

    // зажим внутри панели (если панель уже тултипа — по левому краю панели)
    const b = help.closest<HTMLElement>('.sim-panel')?.getBoundingClientRect();
    const boundsW = b?.width ?? window.innerWidth;
    const boundsLeft = b?.left ?? 0;
    left = tw + pad * 2 > boundsW
      ? boundsLeft + pad
      : Math.max(boundsLeft + pad, Math.min(left, (b?.right ?? window.innerWidth) - tw - pad));

    // под кнопкой нет места (кнопка у нижнего края) — показываем сверху
    if (top + th > window.innerHeight - pad) top = hr.top - th - gap;
    top = Math.max(pad, top);

    // position:absolute считается от .sim-help → переводим вьюпортные координаты к нему
    tip.style.left = `${Math.round(left - hr.left)}px`;
    tip.style.top = `${Math.round(top - hr.top)}px`;
  }

  // ── Конструктор топологии ──

  /** Клик по сцене в режиме конструктора: стеллаж — поставить горку выбранного размера / убрать,
   *  упаковка — добавить станцию (клик на пустое) / убрать (клик на существующую) */
  protected onSceneClick(event: MouseEvent): void {
    if (!this.editMode()) return;

    const canvas = this.canvas()?.nativeElement;
    const scene = this.scene();
    if (canvas == null || scene == null) return;

    const rect = canvas.getBoundingClientRect();
    const cell = rect.width / scene.topology.width;
    const x = Math.floor((event.clientX - rect.left) / cell);
    const y = Math.floor((event.clientY - rect.top) / cell);

    const topology = this.editableTopology();
    if (topology == null) return;

    if (this.editTool() === 'packing') {
      // станций может быть несколько: клик на пустую клетку — добавить, на существующую — убрать
      if (!this.isWalkable(topology, x, y)) return;
      const idx = topology.packingCells.findIndex(p => p.x === x && p.y === y);
      if (idx >= 0) topology.packingCells.splice(idx, 1);
      else topology.packingCells.push({ x, y });
      this.topologyDirty.set(true);
      this.draw();
      return;
    }

    // стеллаж-горка: клик по существующей — убрать, на свободном месте — поставить выбранного размера
    const shelfIndex = topology.shelves.findIndex(
      s => x >= s.x && x < s.x + s.widthCells && y >= s.y && y < s.y + s.heightCells
    );
    if (shelfIndex >= 0) {
      topology.shelves.splice(shelfIndex, 1);
    } else {
      const w = this.editShelfWidth();
      if (!this.canPlaceShelf(topology, x, y, w, 2)) return;
      topology.shelves.push({
        id: Math.max(0, ...topology.shelves.map(s => s.id)) + 1,
        x,
        y,
        widthCells: w,
        heightCells: 2,
        zone: 0,
        levels: 2,
        slots: []
      });
    }

    this.topologyDirty.set(true);
    this.draw();
  }

  /** Рабочая копия топологии: результат прогона или текущая правка */
  private editableTopology(): TopologyModel | null {
    if (this.editedTopology != null) return this.editedTopology;

    const scene = this.scene();
    if (scene == null) return null;

    this.editedTopology = structuredClone(scene.topology);
    return this.editedTopology;
  }

  private isWalkable(topology: TopologyModel, x: number, y: number): boolean {
    if (x < 0 || y < 0 || x >= topology.width || y >= topology.height) return false;
    if (topology.blocks.some(b => b.x === x && b.y === y)) return false;
    return !topology.shelves.some(
      s => x >= s.x && x < s.x + s.widthCells && y >= s.y && y < s.y + s.heightCells
    );
  }

  /** Горка шириной w × высотой h встаёт только целиком на свободные проходимые клетки */
  private canPlaceShelf(topology: TopologyModel, x: number, y: number, w: number, h: number): boolean {
    for (let dx = 0; dx < w; dx++) {
      for (let dy = 0; dy < h; dy++) {
        if (!this.isWalkable(topology, x + dx, y + dy)) return false;
      }
    }

    return true;
  }

  /** Наведение на сцену в конструкторе: клетка под курсором для призрака-превью.
   *  Перерисовываем только при смене клетки, а не на каждый mousemove */
  protected onSceneMove(event: MouseEvent): void {
    if (!this.editMode() || this.viewMode() !== '2d') return;

    const canvas = this.canvas()?.nativeElement;
    const scene = this.scene();
    if (canvas == null || scene == null) return;

    const rect = canvas.getBoundingClientRect();
    const cell = rect.width / scene.topology.width;
    const x = Math.floor((event.clientX - rect.left) / cell);
    const y = Math.floor((event.clientY - rect.top) / cell);
    if (this.hoverCell?.x === x && this.hoverCell?.y === y) return;

    this.hoverCell = { x, y };
    this.draw();
  }

  protected onSceneLeave(): void {
    if (this.hoverCell != null) {
      this.hoverCell = null;
      this.draw();
    }
  }

  // ── Отрисовка ──

  private draw(): void {
    // в 3D-режиме canvas скрыт — 2D-отрисовка не нужна
    if (this.viewMode() === '3d' && this.threeState() === 'ready') return;

    const canvas = this.canvas()?.nativeElement;
    const scene = this.scene();
    if (canvas == null || scene == null) return;

    // конструктор правит cloned-топологию, а scene() показывает раскладку прогона —
    // рисуем именно правки, иначе клики «не видны». Пикеры/трails/тепловая карта
    // относятся к старой раскладке, в режиме правки они скрыты (устарели бы)
    const editing = this.editMode() && this.editedTopology != null;
    const view: SceneData = editing
      ? { topology: this.editedTopology!, trace: [], heatmap: [] }
      : scene;

    const width = canvas.clientWidth;
    if (width === 0) return;

    const cell = width / view.topology.width;
    const height = cell * view.topology.height;

    canvas.width = Math.round(width * devicePixelRatio);
    canvas.height = Math.round(height * devicePixelRatio);
    canvas.style.height = `${height}px`;

    const ctx = canvas.getContext('2d');
    if (ctx == null) return;

    ctx.setTransform(devicePixelRatio, 0, 0, devicePixelRatio, 0, 0);
    ctx.clearRect(0, 0, width, height);

    // тёмная сцена «консоли»: пол — тёмный сланец
    ctx.fillStyle = '#0d1420';
    ctx.fillRect(0, 0, width, height);

    this.drawGrid(ctx, view, cell, width, height);
    if (this.showHeatmap()) this.drawHeatmap(ctx, view, cell);
    this.drawBlocks(ctx, view, cell);
    this.drawBuffer(ctx, view, cell);
    this.drawShelves(ctx, view, cell);
    if (!editing) this.drawMovedSkus(ctx, view, cell);
    this.drawPacking(ctx, view, cell);
    if (editing) this.drawEditPreview(ctx, view, cell);
    this.drawDoors(ctx, view, cell);
    if (this.showTrails()) this.drawTrails(ctx, view, cell);
    this.drawPickers(ctx, view, cell);
  }

  /**
   * Призрак-превью в конструкторе: показываем, что встанет под курсор ДО клика —
   * горка (зелёная встанет / красная нет) или станция упаковки. Без превью расстановка
   * ощущалась «кривой»: не видно, куда встанет стеллаж до клика
   */
  private drawEditPreview(ctx: CanvasRenderingContext2D, view: SceneData, cell: number): void {
    const hc = this.hoverCell;
    if (hc == null) return;

    if (this.editTool() === 'packing') {
      const occupied = view.topology.packingCells.some(p => p.x === hc.x && p.y === hc.y);
      ctx.fillStyle = occupied ? 'rgba(248, 113, 113, 0.5)' : 'rgba(52, 211, 153, 0.55)';
      ctx.beginPath();
      ctx.arc((hc.x + 0.5) * cell, (hc.y + 0.5) * cell, cell * 0.34, 0, Math.PI * 2);
      ctx.fill();
      return;
    }

    const w = this.editShelfWidth();
    const h = 2;
    const ok = this.canPlaceShelf(view.topology, hc.x, hc.y, w, h);
    const fill = ok ? 'rgba(52, 211, 153, 0.38)' : 'rgba(248, 113, 113, 0.38)';
    const stroke = ok ? 'rgba(52, 211, 153, 0.95)' : 'rgba(248, 113, 113, 0.95)';
    ctx.fillStyle = fill;
    ctx.fillRect(hc.x * cell, hc.y * cell, w * cell, h * cell);
    ctx.strokeStyle = stroke;
    ctx.lineWidth = 2;
    ctx.strokeRect(hc.x * cell + 1, hc.y * cell + 1, w * cell - 2, h * cell - 2);
  }

  /**
   * Сравнение «После»: кольцом подсвечиваем клетки-проходы слотов, где стоят товары,
   * переехавшие при оптимизации, — иначе эффект «выкладки» невидим (стеллажи на месте,
   * меняются только товары). Кольца — на новых местах переехавших SKU
   */
  private drawMovedSkus(ctx: CanvasRenderingContext2D, view: SceneData, cell: number): void {
    if (this.mode() !== 'compare' || this.phase() !== 'after') return;

    // кольца только у топ-10 ходовых переехавших — все 141 были бы шумом, а не историей
    const moved = this.highlightedMovedSkuIds();
    if (moved.size === 0) return;

    ctx.strokeStyle = '#f59e0b';
    ctx.lineWidth = Math.max(1.5, cell * 0.14);
    for (const shelf of view.topology.shelves) {
      for (const slot of shelf.slots) {
        if (slot.skuId == null || !moved.has(slot.skuId)) continue;
        ctx.beginPath();
        ctx.arc((slot.facing.x + 0.5) * cell, (slot.facing.y + 0.5) * cell, cell * 0.36, 0, Math.PI * 2);
        ctx.stroke();
      }
    }
  }

  private drawGrid(
    ctx: CanvasRenderingContext2D, scene: SceneData, cell: number, width: number, height: number
  ): void {
    ctx.strokeStyle = 'rgba(148, 163, 184, 0.07)';
    ctx.lineWidth = 1;
    ctx.beginPath();
    for (let x = 0; x <= scene.topology.width; x += 2) {
      ctx.moveTo(x * cell, 0);
      ctx.lineTo(x * cell, height);
    }
    for (let y = 0; y <= scene.topology.height; y += 2) {
      ctx.moveTo(0, y * cell);
      ctx.lineTo(width, y * cell);
    }
    ctx.stroke();
  }

  private drawHeatmap(ctx: CanvasRenderingContext2D, scene: SceneData, cell: number): void {
    let max = 0;
    for (const column of scene.heatmap) {
      for (const value of column) {
        if (value > max) max = value;
      }
    }
    if (max === 0) return;

    for (let x = 0; x < scene.heatmap.length; x++) {
      for (let y = 0; y < scene.heatmap[x].length; y++) {
        const value = scene.heatmap[x][y];
        if (value === 0) continue;
        // тёплое свечение затора: от янтарного к красному по мере проходов
        const t = value / max;
        ctx.fillStyle = `rgba(${Math.round(239 + 16 * t)}, ${Math.round(109 - 60 * t)}, 68, ${0.16 + 0.5 * t})`;
        ctx.fillRect(x * cell, y * cell, cell, cell);
      }
    }
  }

  private drawShelves(ctx: CanvasRenderingContext2D, scene: SceneData, cell: number): void {
    for (const shelf of scene.topology.shelves) {
      const x = shelf.x * cell;
      const y = shelf.y * cell;
      const w = shelf.widthCells * cell;
      const h = shelf.heightCells * cell;

      ctx.fillStyle = ZONE_COLORS[shelf.zone] ?? ZONE_COLORS[0];
      ctx.fillRect(x, y, w, h);

      // верхняя кромка яруса — стеллаж читается объёмом
      ctx.fillStyle = 'rgba(255, 255, 255, 0.22)';
      ctx.fillRect(x, y, w, Math.max(1, h * 0.14));
      ctx.strokeStyle = ZONE_BORDERS[shelf.zone] ?? ZONE_BORDERS[0];
      ctx.lineWidth = 1;
      ctx.strokeRect(x + 0.5, y + 0.5, w - 1, h - 1);
    }
  }

  /** Стены, колонны и вырезы — непроходимые клетки помещения */
  private drawBlocks(ctx: CanvasRenderingContext2D, scene: SceneData, cell: number): void {
    for (const block of scene.topology.blocks) {
      ctx.fillStyle = '#3c4a63';
      ctx.fillRect(block.x * cell, block.y * cell, cell, cell);
      ctx.fillStyle = 'rgba(148, 163, 184, 0.18)';
      ctx.fillRect(block.x * cell, block.y * cell, cell, Math.max(1, cell * 0.12));
    }
  }

  /** Буфер выдачи под курьеров — голубая зона у двери */
  private drawBuffer(ctx: CanvasRenderingContext2D, scene: SceneData, cell: number): void {
    if (scene.topology.bufferCells.length === 0) return;
    ctx.fillStyle = 'rgba(56, 189, 248, 0.18)';
    for (const b of scene.topology.bufferCells) {
      ctx.fillRect(b.x * cell, b.y * cell, cell, cell);
    }
  }

  /** Двери помещения — жёлтые метки на контуре */
  private drawDoors(ctx: CanvasRenderingContext2D, scene: SceneData, cell: number): void {
    ctx.fillStyle = '#f59e0b';
    for (const door of scene.topology.doors) {
      ctx.fillRect(door.x * cell + cell * 0.25, door.y * cell + cell * 0.25, cell * 0.5, cell * 0.5);
    }
  }

  private drawPacking(ctx: CanvasRenderingContext2D, scene: SceneData, cell: number): void {
    for (const station of scene.topology.packingCells) {
      ctx.fillStyle = '#8b9bb4';
      ctx.fillRect(station.x * cell - cell * 0.2, station.y * cell - cell * 0.2, cell * 1.4, cell * 1.4);
      ctx.fillStyle = '#0d1420';
      ctx.font = `${Math.max(10, cell * 0.9)}px sans-serif`;
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText('📦', (station.x + 0.5) * cell, (station.y + 0.5) * cell);
    }
  }

  private drawTrails(ctx: CanvasRenderingContext2D, scene: SceneData, cell: number): void {
    const trace = scene.trace;
    if (trace.length === 0) return;

    const current = Math.min(Math.floor(this.frame()), trace.length - 1);
    const from = Math.max(0, current - TRAIL_FRAMES);

    ctx.strokeStyle = 'rgba(34, 211, 238, 0.4)';
    ctx.lineWidth = Math.max(1.5, cell * 0.12);
    for (let picker = 0; picker < trace[current].pickers.length; picker++) {
      ctx.beginPath();
      let started = false;
      for (let tick = from; tick <= current; tick++) {
        const frame = trace[tick].pickers[picker];
        if (frame == null) continue;
        if (!started) {
          ctx.moveTo((frame.x + 0.5) * cell, (frame.y + 0.5) * cell);
          started = true;
        } else {
          ctx.lineTo((frame.x + 0.5) * cell, (frame.y + 0.5) * cell);
        }
      }
      ctx.stroke();
    }
  }

  private drawPickers(ctx: CanvasRenderingContext2D, scene: SceneData, cell: number): void {
    const trace = scene.trace;
    if (trace.length === 0) return;

    const current = Math.min(Math.floor(this.frame()), trace.length - 1);
    const radius = Math.max(4, cell * 0.38);

    for (const frame of trace[current].pickers) {
      const cx = (frame.x + 0.5) * cell;
      const cy = (frame.y + 0.5) * cell;
      const color = ACTIVITY_COLORS[frame.activity] ?? ACTIVITY_COLORS[0];

      // мягкое свечение пикера — на тёмном полу читается силуэт
      ctx.beginPath();
      ctx.arc(cx, cy, radius * 1.7, 0, Math.PI * 2);
      ctx.fillStyle = `${color}33`;
      ctx.fill();

      ctx.beginPath();
      ctx.arc(cx, cy, radius, 0, Math.PI * 2);
      ctx.fillStyle = color;
      ctx.fill();
      ctx.strokeStyle = 'rgba(13, 20, 32, 0.9)';
      ctx.lineWidth = 1.5;
      ctx.stroke();
    }
  }
}