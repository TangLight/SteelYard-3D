/**
 * MeasureTool3D.ts —— 三维空间测距工具
 *
 * 【图形学原理：三维测距为什么比"屏幕像素测距"准】
 * 屏幕像素测距受透视影响：同一个 10m 的垛位，离相机远时占的像素少。
 * 本工具直接在"世界坐标系"里取两点的三维坐标，用欧氏距离公式求长度，
 * 结果与视角无关，精度只取决于拾取点的世界坐标精度（单位：米，精确到 0.01m）。
 *
 * 【图形学原理：为什么用圆柱体画线段】
 * WebGL 的 LineBasicMaterial 固定 1 像素宽，在 4K 屏或远景下几乎看不见。
 * 用一根细圆柱把两点连起来，宽度会随透视自然变化，视觉上更接近"实体测量绳"。
 */

import * as THREE from 'three';
import type { MeasureResult, YardSceneCallbacks } from '../types/yard';
import { distance3D, midpoint3D } from './CoordTransform';

export class MeasureTool3D {
  /** 测量线、端点与标签的挂载点 */
  readonly group: THREE.Group = new THREE.Group();

  private readonly callbacks: YardSceneCallbacks;

  private enabled = false;

  private readonly points: THREE.Vector3[] = [];

  private readonly endpointGeometry: THREE.SphereGeometry;

  private readonly endpointMaterial: THREE.MeshBasicMaterial;

  private readonly lineGeometry: THREE.CylinderGeometry;

  private readonly lineMaterial: THREE.MeshBasicMaterial;

  private readonly endpoints: THREE.Mesh[] = [];

  private lineMesh: THREE.Mesh | null = null;

  private labelSprite: THREE.Sprite | null = null;

  private labelTexture: THREE.CanvasTexture | null = null;

  private labelMaterial: THREE.SpriteMaterial | null = null;

  constructor(callbacks: YardSceneCallbacks = {}) {
    this.group.name = 'MeasureTool3D';
    this.callbacks = callbacks;

    this.endpointGeometry = new THREE.SphereGeometry(0.28, 16, 16);
    this.endpointMaterial = new THREE.MeshBasicMaterial({ color: 0xfacc15 });

    // 单位高度圆柱：靠 scale.y 拉伸成任意长度的线段
    this.lineGeometry = new THREE.CylinderGeometry(0.06, 0.06, 1, 8);
    this.lineMaterial = new THREE.MeshBasicMaterial({
      color: 0x22d3ee,
      transparent: true,
      opacity: 0.95,
    });
  }

  /** 当前是否处于测距模式 */
  get isEnabled(): boolean {
    return this.enabled;
  }

  /** 开/关测距模式；关闭时清空当前测量 */
  setEnabled(enabled: boolean): void {
    if (this.enabled === enabled) return;
    this.enabled = enabled;
    if (!enabled) {
      this.clear();
    }
  }

  /**
   * 追加一个测量点。
   * 已有两点时再点击 = 开启下一次测量（先清空再落第一个点）。
   */
  addPoint(point: THREE.Vector3): void {
    if (!this.enabled) return;
    if (this.points.length >= 2) {
      this.clear();
    }

    const cloned = point.clone();
    this.points.push(cloned);

    const endpoint = new THREE.Mesh(this.endpointGeometry, this.endpointMaterial);
    endpoint.position.copy(cloned);
    endpoint.name = 'MeasureEndpoint';
    this.group.add(endpoint);
    this.endpoints.push(endpoint);

    if (this.points.length === 1) {
      // 只落了一个点：还没有距离可报
      this.callbacks.onMeasureUpdate?.(null);
      return;
    }

    this.buildSegment();
  }

  /** 清空全部测量图形并回调 null */
  clear(): void {
    this.points.length = 0;
    for (const endpoint of this.endpoints) {
      this.group.remove(endpoint);
    }
    this.endpoints.length = 0;

    if (this.lineMesh) {
      this.group.remove(this.lineMesh);
      this.lineMesh = null;
    }
    this.disposeLabel();
    this.callbacks.onMeasureUpdate?.(null);
  }

  /** 每帧调用：端点小球呼吸缩放，提示"可继续点击" */
  update(elapsedSeconds: number): void {
    const pulse = 1 + 0.18 * Math.sin(elapsedSeconds * 5);
    for (const endpoint of this.endpoints) {
      endpoint.scale.setScalar(pulse);
    }
  }

  /** 释放 GPU 资源 */
  dispose(): void {
    this.clear();
    this.endpointGeometry.dispose();
    this.endpointMaterial.dispose();
    this.lineGeometry.dispose();
    this.lineMaterial.dispose();
    this.group.clear();
  }

  private buildSegment(): void {
    const [start, end] = this.points;
    const distance = distance3D(start, end);
    const mid = midpoint3D(start, end);

    // 圆柱默认沿 Y 轴；用 quaternion 把 Y 轴旋到 (end - start) 方向
    const direction = new THREE.Vector3().subVectors(end, start);
    const length = direction.length();
    const line = new THREE.Mesh(this.lineGeometry, this.lineMaterial);
    line.position.copy(mid);
    line.scale.set(1, Math.max(length, 0.001), 1);
    line.quaternion.setFromUnitVectors(
      new THREE.Vector3(0, 1, 0),
      direction.clone().normalize(),
    );
    line.name = 'MeasureLine';
    this.group.add(line);
    this.lineMesh = line;

    this.buildLabel(mid, distance);

    const result: MeasureResult = {
      distanceMeters: Number(distance.toFixed(2)),
      start: [start.x, start.y, start.z],
      end: [end.x, end.y, end.z],
    };
    this.callbacks.onMeasureUpdate?.(result);
  }

  /** Canvas 绘制米制距离标签 → Sprite（始终朝向相机） */
  private buildLabel(mid: THREE.Vector3, distance: number): void {
    if (typeof document === 'undefined') return;

    const canvas = document.createElement('canvas');
    canvas.width = 384;
    canvas.height = 128;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    ctx.fillStyle = 'rgba(8, 15, 30, 0.9)';
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    ctx.strokeStyle = '#22d3ee';
    ctx.lineWidth = 6;
    ctx.strokeRect(3, 3, canvas.width - 6, canvas.height - 6);
    ctx.fillStyle = '#facc15';
    ctx.font = "bold 60px 'Consolas', 'Menlo', monospace";
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(`${distance.toFixed(2)} m`, canvas.width / 2, canvas.height / 2 + 4);

    this.disposeLabel();
    this.labelTexture = new THREE.CanvasTexture(canvas);
    this.labelTexture.colorSpace = THREE.SRGBColorSpace;
    this.labelMaterial = new THREE.SpriteMaterial({
      map: this.labelTexture,
      transparent: true,
      depthWrite: false,
      depthTest: false,
    });
    const sprite = new THREE.Sprite(this.labelMaterial);
    sprite.name = 'MeasureLabel';
    sprite.position.set(mid.x, mid.y + 1.6, mid.z);
    sprite.scale.set(6, (6 * canvas.height) / canvas.width, 1);
    this.group.add(sprite);
    this.labelSprite = sprite;
  }

  private disposeLabel(): void {
    if (this.labelSprite) {
      this.group.remove(this.labelSprite);
      this.labelSprite = null;
    }
    this.labelTexture?.dispose();
    this.labelTexture = null;
    this.labelMaterial?.dispose();
    this.labelMaterial = null;
  }
}