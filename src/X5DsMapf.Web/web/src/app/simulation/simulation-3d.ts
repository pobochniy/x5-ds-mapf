/**
 * 3D-сцена даркстора на Three.js (спец. simulation, 8): «вау-эффект» витрины —
 * объёмный зал с инстанс-стеллажами зон, несущими колоннами и стенами комнат,
 * пикеры с тележками едут по треду смены (интерполяция между кадрами), пол
 * светится тепловой картой трафика. Орбитальный контрол с демпфированием и
 * кинематографичный облёт камеры при первом входе.
 *
 * Модуль грузится лениво (`import()` из компонента) — three.js не уезжает в
 * initial-бандл. В jsdom (тесты) WebGL-контекста нет: компонент не инициализирует
 * сцену и остаётся на 2D.
 */
import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import type { SceneData } from './simulation.models';

/** Цвета зон температурной цепочки — те же, что на 2D-сцене */
const ZONE_COLORS = [0xf59e0b, 0x3b82f6, 0x06b6d4];

/** Цвета пикеров по состоянию: стоит, идёт, выбирает, упаковывает */
const ACTIVITY_COLORS = [0x9ca3af, 0x22c55e, 0xeab308, 0xa855f7];

/** Высота одного яруса стеллажа в мировых единицах (ячейка = 1) */
const LEVEL_HEIGHT = 0.34;

/** Высота стены/колонны */
const WALL_HEIGHT = 1.9;

/** Долгота захода камеры, мс */
const INTRO_MS = 2600;

interface PickerVisual {
  group: THREE.Group;
  body: THREE.MeshStandardMaterial;
}

/**
 * Сцена даркстора: один экземпляр на контейнер. `setData` пересобирает зал
 * (смена фазы «До/После» или пресета), `setFrame` двигает пикеров, собственный
 * rAF-цикл рендерит и интерполирует движение
 */
export class DarkstoreScene3D {
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly camera: THREE.PerspectiveCamera;
  private readonly controls: OrbitControls;
  /**
   * Гейт колеса: зум ONLY при зажатом Ctrl. Обычное колесо прокручивает страницу —
   * жюри листает вниз к кнопке «Оптимизировать», а зал не улетает вдаль (фидбек прогона)
   */
  private readonly gateWheelZoom = (e: WheelEvent): void => {
    this.controls.enableZoom = e.ctrlKey;
  };
  private readonly observer: ResizeObserver;

  private readonly content = new THREE.Group();
  private readonly pickerVisuals: PickerVisual[] = [];
  private heatmapTexture: THREE.CanvasTexture | null = null;
  private sun: THREE.DirectionalLight | null = null;

  private data: SceneData | null = null;
  private frame = 0;
  private rafId: number | null = null;
  private introStart = 0;
  private introDone = false;
  private disposed = false;

  private readonly cameraTarget = new THREE.Vector3();
  private readonly introFrom = new THREE.Vector3();
  private readonly introTo = new THREE.Vector3();

  constructor(private readonly container: HTMLElement) {
    this.renderer = new THREE.WebGLRenderer({ antialias: true, alpha: false });
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.05;
    container.appendChild(this.renderer.domElement);

    this.scene.background = new THREE.Color(0x0a0f1a);
    this.scene.fog = new THREE.Fog(0x0a0f1a, 90, 220);
    this.scene.add(this.content);

    this.camera = new THREE.PerspectiveCamera(50, 1, 0.1, 600);
    this.controls = new OrbitControls(this.camera, this.renderer.domElement);
    this.controls.enableDamping = true;
    this.controls.dampingFactor = 0.08;
    this.controls.minDistance = 12;
    this.controls.maxDistance = 200;
    this.controls.maxPolarAngle = Math.PI * 0.47;
    this.controls.enabled = false;
    // capture-фаза срабатывает раньше wheel-листенера OrbitControls: без Ctrl зум выключен,
    // и OrbitControls не preventDefault-ит — страница прокручивается нормально
    this.renderer.domElement.addEventListener('wheel', this.gateWheelZoom, { capture: true, passive: true });

    this.addLights();

    this.observer = new ResizeObserver(() => this.resize());
    this.observer.observe(container);
    this.resize();
  }

  private addLights(): void {
    const hemi = new THREE.HemisphereLight(0xbcd4ff, 0x1a2233, 0.75);
    this.scene.add(hemi);

    const sun = new THREE.DirectionalLight(0xffffff, 1.5);
    sun.position.set(40, 70, 25);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    sun.shadow.camera.near = 10;
    sun.shadow.camera.far = 320;
    const extent = 130;
    sun.shadow.camera.left = -extent;
    sun.shadow.camera.right = extent;
    sun.shadow.camera.top = extent;
    sun.shadow.camera.bottom = -extent;
    sun.shadow.bias = -0.0004;
    this.scene.add(sun);
    this.scene.add(sun.target);
    this.sun = sun;

    const rim = new THREE.DirectionalLight(0x67e8f9, 0.35);
    rim.position.set(-50, 30, -40);
    this.scene.add(rim);
  }

  /** Пересобрать зал под новые данные сцены (топология, тред, тепловая карта) */
  setData(data: SceneData): void {
    if (this.disposed) return;
    this.data = data;
    this.clearContent();
    this.buildFloor(data);
    this.buildShelves(data);
    this.buildBlocks(data);
    this.buildZones(data);
    this.buildPickers(data);
    this.frameCamera(data);
  }

  private clearContent(): void {
    for (const visual of this.pickerVisuals) {
      visual.group.traverse(obj => {
        if (obj instanceof THREE.Mesh) {
          obj.geometry.dispose();
          (obj.material as THREE.Material).dispose();
        }
      });
      this.content.remove(visual.group);
    }

    this.pickerVisuals.length = 0;
    this.content.traverse(obj => {
      if (obj instanceof THREE.Mesh || obj instanceof THREE.InstancedMesh) {
        obj.geometry.dispose();
        const material = obj.material;
        if (Array.isArray(material)) material.forEach(m => m.dispose());
        else material.dispose();
      }
    });
    this.content.clear();
    this.heatmapTexture?.dispose();
    this.heatmapTexture = null;
  }

  /** Пол: тёмный сланец + светящаяся тепловая карта трафика поверх */
  private buildFloor(data: SceneData): void {
    const { width, height } = data.topology;

    const base = new THREE.Mesh(
      new THREE.PlaneGeometry(width, height),
      new THREE.MeshStandardMaterial({ color: 0x141b29, roughness: 0.96, metalness: 0.0 })
    );
    base.rotation.x = -Math.PI / 2;
    base.position.set(width / 2, 0, height / 2);
    base.receiveShadow = true;
    this.content.add(base);

    const texture = this.makeHeatmapTexture(data);
    if (texture != null) {
      const glow = new THREE.Mesh(
        new THREE.PlaneGeometry(width, height),
        new THREE.MeshBasicMaterial({
          map: texture, transparent: true, blending: THREE.AdditiveBlending, depthWrite: false
        })
      );
      glow.rotation.x = -Math.PI / 2;
      glow.position.set(width / 2, 0.02, height / 2);
      this.content.add(glow);
    }
  }

  private makeHeatmapTexture(data: SceneData): THREE.CanvasTexture | null {
    const { width, height } = data.topology;
    let max = 0;
    for (const column of data.heatmap) {
      for (const value of column) if (value > max) max = value;
    }
    if (max === 0) return null;

    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const ctx = canvas.getContext('2d');
    if (ctx == null) return null;

    ctx.clearRect(0, 0, width, height);
    for (let x = 0; x < width; x++) {
      for (let y = 0; y < height; y++) {
        const value = data.heatmap[x]?.[y] ?? 0;
        if (value === 0) continue;
        const t = value / max;
        const r = Math.round(239 + 16 * t);
        const g = Math.round(109 - 60 * t);
        ctx.fillStyle = `rgba(${r}, ${g}, 68, ${0.10 + 0.62 * t})`;
        ctx.fillRect(x, y, 1, 1);
      }
    }

    const texture = new THREE.CanvasTexture(canvas);
    texture.colorSpace = THREE.SRGBColorSpace;
    texture.magFilter = THREE.LinearFilter;
    texture.minFilter = THREE.LinearFilter;
    this.heatmapTexture = texture;
    return texture;
  }

  /** Стеллажи: boxes по зонам, высота — от числа ярусов */
  private buildShelves(data: SceneData): void {
    const unit = new THREE.BoxGeometry(1, 1, 1);
    const byZone = new Map<number, THREE.MeshStandardMaterial>();

    for (const shelf of data.topology.shelves) {
      const h = shelf.levels * LEVEL_HEIGHT + 0.06;
      let material = byZone.get(shelf.zone);
      if (material == null) {
        const color = ZONE_COLORS[shelf.zone] ?? ZONE_COLORS[0];
        material = new THREE.MeshStandardMaterial({
          color, roughness: 0.55, metalness: 0.08, emissive: color, emissiveIntensity: 0.12
        });
        byZone.set(shelf.zone, material);
      }

      const mesh = new THREE.Mesh(unit, material);
      mesh.scale.set(shelf.widthCells, h, shelf.heightCells);
      mesh.position.set(shelf.x + shelf.widthCells / 2, h / 2, shelf.y + shelf.heightCells / 2);
      mesh.castShadow = true;
      mesh.receiveShadow = true;
      this.content.add(mesh);
    }
  }

  /** Стены, колонны и вырезы — один InstancedMesh */
  private buildBlocks(data: SceneData): void {
    const blocks = data.topology.blocks;
    if (blocks.length === 0) return;

    const geometry = new THREE.BoxGeometry(1, 1, 1);
    const material = new THREE.MeshStandardMaterial({ color: 0x3c4a63, roughness: 0.92, metalness: 0.04 });
    const instanced = new THREE.InstancedMesh(geometry, material, blocks.length);
    instanced.castShadow = true;
    instanced.receiveShadow = true;

    const matrix = new THREE.Matrix4();
    blocks.forEach((block, i) => {
      matrix.makeScale(1, WALL_HEIGHT, 1);
      matrix.setPosition(block.x + 0.5, WALL_HEIGHT / 2, block.y + 0.5);
      instanced.setMatrixAt(i, matrix);
    });
    instanced.instanceMatrix.needsUpdate = true;
    this.content.add(instanced);
  }

  /** Станции упаковки, буфер выдачи и двери */
  private buildZones(data: SceneData): void {
    const { topology } = data;

    const padGeometry = new THREE.BoxGeometry(0.9, 0.12, 0.9);
    const padMaterial = new THREE.MeshStandardMaterial({ color: 0x8b9bb4, roughness: 0.5, metalness: 0.2 });
    for (const station of topology.packingCells) {
      const pad = new THREE.Mesh(padGeometry, padMaterial);
      pad.position.set(station.x + 0.5, 0.06, station.y + 0.5);
      pad.castShadow = true;
      pad.receiveShadow = true;
      this.content.add(pad);
    }

    if (topology.bufferCells.length > 0) {
      const minX = Math.min(...topology.bufferCells.map(c => c.x));
      const maxX = Math.max(...topology.bufferCells.map(c => c.x)) + 1;
      const minY = Math.min(...topology.bufferCells.map(c => c.y));
      const maxY = Math.max(...topology.bufferCells.map(c => c.y)) + 1;
      const buffer = new THREE.Mesh(
        new THREE.PlaneGeometry(maxX - minX, maxY - minY),
        new THREE.MeshBasicMaterial({ color: 0x38bdf8, transparent: true, opacity: 0.16, depthWrite: false })
      );
      buffer.rotation.x = -Math.PI / 2;
      buffer.position.set((minX + maxX) / 2, 0.03, (minY + maxY) / 2);
      this.content.add(buffer);
    }

    const doorGeometry = new THREE.BoxGeometry(0.7, 0.1, 0.7);
    const doorMaterial = new THREE.MeshStandardMaterial({
      color: 0xf59e0b, emissive: 0xf59e0b, emissiveIntensity: 0.4, roughness: 0.4
    });
    for (const door of topology.doors) {
      const marker = new THREE.Mesh(doorGeometry, doorMaterial);
      marker.position.set(door.x + 0.5, 0.05, door.y + 0.5);
      this.content.add(marker);
    }
  }

  /** Пикеры: капсула-корпус, голова, тележка; цвет — по состоянию */
  private buildPickers(data: SceneData): void {
    const count = data.trace[0]?.pickers.length ?? 0;
    if (count === 0) return;

    const bodyGeometry = new THREE.CapsuleGeometry(0.17, 0.34, 4, 10);
    const headGeometry = new THREE.SphereGeometry(0.13, 12, 10);
    const cartGeometry = new THREE.BoxGeometry(0.34, 0.24, 0.26);
    const cartMaterial = new THREE.MeshStandardMaterial({ color: 0x64748b, roughness: 0.6, metalness: 0.3 });

    for (let i = 0; i < count; i++) {
      const group = new THREE.Group();
      const body = new THREE.MeshStandardMaterial({
        color: ACTIVITY_COLORS[0], emissive: ACTIVITY_COLORS[0], emissiveIntensity: 0.35, roughness: 0.5
      });

      const torso = new THREE.Mesh(bodyGeometry, body);
      torso.position.y = 0.34;
      torso.castShadow = true;
      group.add(torso);

      const head = new THREE.Mesh(headGeometry, new THREE.MeshStandardMaterial({ color: 0xf1f5f9, roughness: 0.7 }));
      head.position.y = 0.72;
      head.castShadow = true;
      group.add(head);

      const cart = new THREE.Mesh(cartGeometry, cartMaterial);
      cart.position.set(0.32, 0.14, 0);
      cart.castShadow = true;
      group.add(cart);

      this.content.add(group);
      this.pickerVisuals.push({ group, body });
    }
  }

  /** Камера и облёт: от высокого плана к рабочему ракурсу; свет — в центр зала */
  private frameCamera(data: SceneData): void {
    const { width, height } = data.topology;
    this.cameraTarget.set(width / 2, 0, height / 2);
    this.controls.target.copy(this.cameraTarget);

    if (this.sun != null) {
      this.sun.position.set(width / 2 + 40, 70, height / 2 + 25);
      this.sun.target.position.copy(this.cameraTarget);
      this.sun.target.updateMatrixWorld();
    }

    const span = Math.max(width, height);
    this.introTo.set(width / 2 + span * 0.15, span * 0.85, height / 2 + span * 1.05);
    this.introFrom.set(width / 2, span * 1.9, height / 2 + span * 0.35);

    this.camera.position.copy(this.introFrom);
    this.camera.lookAt(this.cameraTarget);
    this.introStart = performance.now();
    this.introDone = false;
    this.controls.enabled = false;
  }

  /** Двигать пикеров к кадру `frame` (интерполяция между тиками треда) */
  setFrame(frame: number): void {
    this.frame = frame;
  }

  start(): void {
    if (this.disposed || this.rafId != null) return;
    const loop = () => {
      if (this.disposed) return;
      this.render();
      this.rafId = requestAnimationFrame(loop);
    };
    this.rafId = requestAnimationFrame(loop);
  }

  stop(): void {
    if (this.rafId != null) {
      cancelAnimationFrame(this.rafId);
      this.rafId = null;
    }
  }

  private render(): void {
    const now = performance.now();

    if (!this.introDone) {
      const t = Math.min(1, (now - this.introStart) / INTRO_MS);
      const eased = t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
      this.camera.position.lerpVectors(this.introFrom, this.introTo, eased);
      this.camera.lookAt(this.cameraTarget);
      if (t >= 1) {
        this.introDone = true;
        this.controls.enabled = true;
      }
    } else {
      this.controls.update();
    }

    this.animatePickers();
    this.renderer.render(this.scene, this.camera);
  }

  private animatePickers(): void {
    const trace = this.data?.trace ?? [];
    if (trace.length === 0) return;

    // frame приходит из компонента и может быть нечисловым/отрицательным —
    //clamp в валидный диапазон, иначе trace[-1]/trace[NaN] роняет рендер-цикл
    const frame = Number.isFinite(this.frame) ? Math.max(0, this.frame) : 0;
    const tick0 = Math.min(Math.floor(frame), trace.length - 1);
    const tick1 = Math.min(tick0 + 1, trace.length - 1);
    const frac = Math.min(1, Math.max(0, frame - tick0));
    const from = trace[tick0]?.pickers ?? [];
    const to = trace[tick1]?.pickers ?? [];

    for (let i = 0; i < this.pickerVisuals.length; i++) {
      const visual = this.pickerVisuals[i];
      const a = from[i];
      const b = to[i];
      if (a == null) continue;

      const x = b != null ? a.x + (b.x - a.x) * frac : a.x;
      const z = b != null ? a.y + (b.y - a.y) * frac : a.y;
      visual.group.position.set(x + 0.5, 0, z + 0.5);

      if (b != null && (b.x !== a.x || b.y !== a.y)) {
        visual.group.rotation.y = Math.atan2(b.x - a.x, b.y - a.y);
      }

      const activity = a.activity ?? 0;
      const color = ACTIVITY_COLORS[activity] ?? ACTIVITY_COLORS[0];
      visual.body.color.setHex(color);
      visual.body.emissive.setHex(color);
    }
  }

  private resize(): void {
    const width = this.container.clientWidth;
    const height = this.container.clientHeight;
    if (width === 0 || height === 0) return;
    this.camera.aspect = width / height;
    this.camera.updateProjectionMatrix();
    this.renderer.setSize(width, height, false);
    this.renderer.domElement.style.width = '100%';
    this.renderer.domElement.style.height = '100%';
  }

  dispose(): void {
    if (this.disposed) return;
    this.disposed = true;
    this.stop();
    this.observer.disconnect();
    this.renderer.domElement.removeEventListener('wheel', this.gateWheelZoom, { capture: true });
    this.clearContent();
    this.controls.dispose();
    this.renderer.dispose();
    this.renderer.domElement.remove();
  }
}