import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { SimulationComponent } from './simulation.component';
import { SimulationApiService } from './simulation-api.service';
import { SimulationRunResponseModel } from './simulation.models';
import { I18nService } from '../shared/i18n/i18n.service';
import { loadAllScopes } from '../shared/i18n/i18n.testing';
import { AlertsService } from '../shared/alerts/alerts.service';
import { serverRefusal } from '../shared/api/server-refusal.mock';

/** Минимальный ответ прогона: одна полка, один пикер, один кадр треда */
function runResponse(completedOrders = 40): SimulationRunResponseModel {
  return {
    metrics: {
      averageDistanceMeters: 51.8,
      averagePickTimeSeconds: 87,
      congestionDelayPercent: 2,
      ordersPerPickerHour: 20.3,
      tripsPerOrder: 1,
      completedOrders,
      totalTicks: 3555
    },
    topology: {
      width: 10,
      height: 10,
      packingCells: [{ x: 2, y: 8 }],
      blocks: [],
      bufferCells: [],
      doors: [],
      shelves: [
        {
          id: 1, x: 1, y: 1, widthCells: 3, heightCells: 2, zone: 0, levels: 2,
          slots: [{ facing: { x: 1, y: 3 }, skuId: 'milk-1l' }]
        }
      ]
    },
    catalog: [],
    trace: [{ tick: 0, pickers: [{ x: 2, y: 8, activity: 1 }] }],
    heatmap: Array.from({ length: 10 }, () => new Array<number>(10).fill(0)),
    orders: []
  };
}

function optimizeResponse(): SimulationRunResponseModel & {
  before: SimulationRunResponseModel['metrics'];
  after: SimulationRunResponseModel['metrics'];
  optimizedTopology: SimulationRunResponseModel['topology'];
  traceAfter: SimulationRunResponseModel['trace'];
  heatmapAfter: number[][];
  distanceImprovementPercent: number;
} {
  return {
    ...runResponse(38),
    before: runResponse(40).metrics,
    after: runResponse(38).metrics,
    optimizedTopology: runResponse().topology,
    traceAfter: runResponse().trace,
    heatmapAfter: runResponse().heatmap,
    distanceImprovementPercent: 21.9
  };
}

/**
 * Экран симулятора (спец. simulation, 8): смена запускается сама при открытии,
 * оптимизация включает сравнение «До/После», конструктор — режим правки топологии.
 * Canvas в jsdom не рисуется (контекста нет) — проверяем состояние и разметку
 */
describe('SimulationComponent', () => {
  let fixture: ComponentFixture<SimulationComponent>;
  let el: HTMLElement;
  let api: {
    presets: ReturnType<typeof vi.fn>;
    run: ReturnType<typeof vi.fn>;
    optimize: ReturnType<typeof vi.fn>;
    catalog: ReturnType<typeof vi.fn>;
  };

  async function render(arrange?: (api: {
    presets: ReturnType<typeof vi.fn>;
    run: ReturnType<typeof vi.fn>;
    optimize: ReturnType<typeof vi.fn>;
    catalog: ReturnType<typeof vi.fn>;
  }) => void): Promise<void> {
    api = {
      presets: vi.fn().mockResolvedValue([
        { id: 'express', name: 'Экспресс', description: 'описание', width: 46, height: 32 }
      ]),
      run: vi.fn().mockResolvedValue(runResponse()),
      optimize: vi.fn().mockResolvedValue(optimizeResponse()),
      catalog: vi.fn().mockResolvedValue([])
    };
    arrange?.(api);

    TestBed.configureTestingModule({
      imports: [SimulationComponent],
      providers: [
        provideZonelessChangeDetection(),
        { provide: SimulationApiService, useValue: api }
      ]
    });
    await loadAllScopes(TestBed.inject(I18nService));
    fixture = TestBed.createComponent(SimulationComponent);
    el = fixture.nativeElement;
    fixture.detectChanges();
    await new Promise(resolve => setTimeout(resolve));
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it('should run the shift on open and show its metrics', async () => {
    await render();

    expect(api.run).toHaveBeenCalledTimes(1);
    expect(el.querySelector('#sim-metrics')!.textContent).toContain('51,8');
    expect(el.querySelector('#sim-run')).not.toBeNull();
  });

  it('should show the comparison after optimization', async () => {
    await render();

    el.querySelector<HTMLButtonElement>('#sim-optimize')!.click();
    fixture.detectChanges();
    await new Promise(resolve => setTimeout(resolve));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(api.optimize).toHaveBeenCalledTimes(1);
    expect(el.querySelector('#sim-compare')).not.toBeNull();
    expect(el.querySelector('#sim-improvement')!.textContent).toContain('21,9');
  });

  it('should switch between before and after phases', async () => {
    await render();
    el.querySelector<HTMLButtonElement>('#sim-optimize')!.click();
    fixture.detectChanges();
    await new Promise(resolve => setTimeout(resolve));
    await fixture.whenStable();
    fixture.detectChanges();

    el.querySelector<HTMLButtonElement>('#sim-phase-before')!.click();
    fixture.detectChanges();

    expect(fixture.componentInstance['phase']()).toBe('before');
    expect(fixture.componentInstance['scene']()?.topology).not.toBeNull();
  });

  it('should toggle the editor and show its hint', async () => {
    await render();

    const edit = el.querySelector<HTMLInputElement>('#sim-edit')!;
    edit.checked = true;
    edit.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    expect(el.textContent).toContain('Клик по сцене');
    expect(el.querySelector('#sim-edit-reset')).toBeNull();
  });

  it('should switch the view mode and drop to 2D for the constructor', async () => {
    await render();

    el.querySelector<HTMLButtonElement>('#sim-view-2d')!.click();
    fixture.detectChanges();
    expect(fixture.componentInstance['viewMode']()).toBe('2d');

    el.querySelector<HTMLButtonElement>('#sim-view-3d')!.click();
    fixture.detectChanges();
    expect(fixture.componentInstance['viewMode']()).toBe('3d');

    // конструктор правит 2D-сцену — включение переводит вид в 2D
    const edit = el.querySelector<HTMLInputElement>('#sim-edit')!;
    edit.checked = true;
    edit.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(fixture.componentInstance['viewMode']()).toBe('2d');
  });

  it('should warn when the server refuses the run', async () => {
    await render(a => a.run.mockRejectedValue(
      serverRefusal(400, 'Топология не прошла проверку', 'simulation.error.invalidTopology')));

    const alerts = TestBed.inject(AlertsService);
    expect(alerts.alerts().length).toBeGreaterThan(0);
  });

  it('should re-run the shift when the preset changes', async () => {
    await render(a => a.presets.mockResolvedValue([
      { id: 'express', name: 'Экспресс', description: '', width: 46, height: 32 },
      { id: 'hub', name: 'Хаб', description: '', width: 116, height: 82 }
    ]));

    const runsBefore = api.run.mock.calls.length;
    const select = el.querySelector<HTMLSelectElement>('#sim-preset')!;
    select.value = 'hub';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await new Promise(resolve => setTimeout(resolve));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.componentInstance['presetId']()).toBe('hub');
    expect(api.run.mock.calls.length).toBeGreaterThan(runsBefore);
  });

  it('should highlight the active phase button', async () => {
    await render();
    el.querySelector<HTMLButtonElement>('#sim-optimize')!.click();
    fixture.detectChanges();
    await new Promise(resolve => setTimeout(resolve));
    await fixture.whenStable();
    fixture.detectChanges();

    // после оптимизации активна фаза «После» — кнопка «До» не горит
    expect(el.querySelector('#sim-phase-after')!.classList.contains('on')).toBe(true);
    expect(el.querySelector('#sim-phase-before')!.classList.contains('on')).toBe(false);

    el.querySelector<HTMLButtonElement>('#sim-phase-before')!.click();
    fixture.detectChanges();
    expect(el.querySelector('#sim-phase-before')!.classList.contains('on')).toBe(true);
    expect(el.querySelector('#sim-phase-after')!.classList.contains('on')).toBe(false);
  });

  it('should mark parameters dirty when a numeric input changes', async () => {
    await render();

    const input = el.querySelector<HTMLInputElement>('#sim-pickers')!;
    input.value = '6';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(fixture.componentInstance['paramsDirty']()).toBe(true);
    expect(el.querySelector('#sim-run')!.textContent).toContain('Пересчитать');
  });
});