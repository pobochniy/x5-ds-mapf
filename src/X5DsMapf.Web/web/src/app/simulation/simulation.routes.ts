import { Routes } from '@angular/router';

/**
 * Симулятор даркстора (спец. simulation, 7 и 8): публичный демо-раздел —
 * без гардов, жюри открывает ссылку и сразу играет
 */
export const simulationRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./simulation.component').then(m => m.SimulationComponent)
  }
];