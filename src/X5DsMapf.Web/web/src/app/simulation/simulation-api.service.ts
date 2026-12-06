import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { BaseApiService } from '../shared/api/base-api.service';
import {
  ExplainRequestModel, ExplainResponseModel,
  SimulationOptimizeResponseModel, SimulationPresetModel, SimulationRunRequestModel,
  SimulationRunResponseModel, SkuModel
} from './simulation.models';

/**
 * API симулятора даркстора (спец. simulation, 7): публичный и stateless — раскладка
 * приезжает в запросе (пресет или топология из конструктора), детерминизм — из seed.
 * Раздел хакатона: без пространства и сессии, поэтому сервис живёт в папке раздела
 */
@Injectable({ providedIn: 'root' })
export class SimulationApiService extends BaseApiService {
  constructor(http: HttpClient) {
    super('Simulation', http);
  }

  /** Пресеты топологии: экспресс-даркстор у дома и крупный хаб */
  presets(signal?: AbortSignal): Promise<SimulationPresetModel[]> {
    return this.get<SimulationPresetModel[]>('Presets', signal);
  }

  /** Каталог SKU — для подписей на клиенте */
  catalog(signal?: AbortSignal): Promise<SkuModel[]> {
    return this.get<SkuModel[]>('Catalog', signal);
  }

  /** Прогон смены: тред, метрики, тепловая карта */
  run(request: SimulationRunRequestModel): Promise<SimulationRunResponseModel> {
    return this.post<SimulationRunResponseModel>('Run', request);
  }

  /** Ре-слоттинг планограммы: «До/После» на одном потоке заказов */
  optimize(request: SimulationRunRequestModel): Promise<SimulationOptimizeResponseModel> {
    return this.post<SimulationOptimizeResponseModel>('Optimize', request);
  }

  /**
   * ИИ-объяснение результата «До/После» одним абзацем (фича витрины, product/hypotheses H8):
   * LLM, если на сервере задан токен в локальном секрете, иначе честный шаблон из тех же чисел.
   * Дёшево и stateless — сервер не пересчитывает смену, а переводит готовые числа в текст
   */
  explain(request: ExplainRequestModel): Promise<ExplainResponseModel> {
    return this.post<ExplainResponseModel>('Explain', request);
  }
}