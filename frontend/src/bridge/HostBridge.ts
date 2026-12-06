/**
 * HostBridge.ts —— 桌面端 WebView2 宿主（C# WinForms / WPF）双向消息桥接层
 *
 * 【设计意图】
 * 浏览器里的三维页面将来要嵌进现有 C# 桌面窗体：表格点选一行 → 宿主发 LOCATE_PLATE →
 * 三维场景定位高亮；三维里点选钢板 → 页面发 PLATE_SELECTED → 宿主刷新详情面板。
 *
 * 【降级策略】
 * 纯浏览器环境下 window.chrome?.webview 为 undefined，桥接层必须安全降级：
 * 不注册监听、不抛异常，发送侧只打一条 console 调试日志（等价于"控制台事件总线"）。
 */

import type { PlateFilterCriteria, PlateRenderItemDto } from '../types/yard';

/** 页面 → 宿主：钢板选中事件 */
export interface HostPlateSelectedMessage {
  type: 'PLATE_SELECTED';
  plate: PlateRenderItemDto | null;
}

/** 宿主 → 页面：定位某张钢板 */
export interface HostLocatePlateMessage {
  type: 'LOCATE_PLATE';
  plateId: string;
}

/** 宿主 → 页面：应用筛选条件 */
export interface HostApplyFilterMessage {
  type: 'APPLY_FILTER';
  filter: PlateFilterCriteria;
}

/** 宿主下发的指令消息联合类型 */
export type HostInboundMessage = HostLocatePlateMessage | HostApplyFilterMessage;

/** WebView2 注入到 window.chrome.webview 的最小宿主接口（只依赖我们真正用到的成员） */
export interface WebViewHostLike {
  postMessage(message: unknown): void;
  addEventListener(type: 'message', listener: (event: { data: unknown }) => void): void;
  removeEventListener(type: 'message', listener: (event: { data: unknown }) => void): void;
}

/** 页面侧指令处理器 */
export interface HostBridgeHandlers {
  onLocatePlate?: (plateId: string) => void;
  onApplyFilter?: (filter: PlateFilterCriteria) => void;
}

export class HostBridge {
  private readonly host: WebViewHostLike | null;

  private readonly handlers: HostBridgeHandlers;

  private readonly boundListener: (event: { data: unknown }) => void;

  private disposed = false;

  /**
   * @param handlers 页面侧指令处理器
   * @param host 可选宿主对象（默认自动探测 window.chrome?.webview；单测可注入假宿主）
   */
  constructor(handlers: HostBridgeHandlers = {}, host?: WebViewHostLike | null) {
    this.handlers = handlers;
    this.host = host === undefined ? HostBridge.resolveHost() : host;
    this.boundListener = (event: { data: unknown }): void => {
      this.handleHostMessage(event?.data);
    };
    if (this.host) {
      this.host.addEventListener('message', this.boundListener);
    }
  }

  /** 探测宿主：只有 WebView2 环境才存在 window.chrome.webview */
  static resolveHost(): WebViewHostLike | null {
    if (typeof window === 'undefined') return null;
    const chrome = (window as unknown as { chrome?: { webview?: WebViewHostLike } }).chrome;
    return chrome?.webview ?? null;
  }

  /** 当前是否运行在桌面宿主中 */
  get isHostAvailable(): boolean {
    return this.host !== null;
  }

  /** 向宿主发送钢板选中事件；浏览器环境下降级为控制台日志 */
  sendPlateSelected(plate: PlateRenderItemDto | null): void {
    const message: HostPlateSelectedMessage = { type: 'PLATE_SELECTED', plate };
    if (!this.host) {
      console.debug('[HostBridge] PLATE_SELECTED（浏览器降级）', message);
      return;
    }
    try {
      this.host.postMessage(message);
    } catch (error) {
      console.warn('[HostBridge] 向宿主发送消息失败', error);
    }
  }

  /** 解析宿主下发的消息；非法消息一律返回 null，绝不抛异常 */
  static parseInbound(raw: unknown): HostInboundMessage | null {
    let payload: unknown = raw;
    if (typeof payload === 'string') {
      try {
        payload = JSON.parse(payload);
      } catch {
        return null;
      }
    }
    if (typeof payload !== 'object' || payload === null) return null;

    const candidate = payload as { type?: unknown; plateId?: unknown; filter?: unknown };
    if (candidate.type === 'LOCATE_PLATE' && typeof candidate.plateId === 'string') {
      return { type: 'LOCATE_PLATE', plateId: candidate.plateId };
    }
    if (candidate.type === 'APPLY_FILTER' && typeof candidate.filter === 'object' && candidate.filter !== null) {
      const rawFilter = candidate.filter as Record<string, unknown>;
      const filter: PlateFilterCriteria = {};
      if (typeof rawFilter.shipNo === 'string') filter.shipNo = rawFilter.shipNo;
      if (typeof rawFilter.grade === 'string') filter.grade = rawFilter.grade;
      if (typeof rawFilter.status === 'string') {
        filter.status = rawFilter.status as PlateFilterCriteria['status'];
      }
      return { type: 'APPLY_FILTER', filter };
    }
    return null;
  }

  /** 移除宿主监听，释放资源 */
  dispose(): void {
    if (this.disposed) return;
    this.disposed = true;
    if (this.host) {
      this.host.removeEventListener('message', this.boundListener);
    }
  }

  private handleHostMessage(raw: unknown): void {
    const message = HostBridge.parseInbound(raw);
    if (!message) return;
    if (message.type === 'LOCATE_PLATE') {
      this.handlers.onLocatePlate?.(message.plateId);
      return;
    }
    this.handlers.onApplyFilter?.(message.filter);
  }
}