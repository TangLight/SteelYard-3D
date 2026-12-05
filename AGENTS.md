# AGENTS.md — SteelYard-3D 项目工程规范

## 1. 项目概述与安全红线
- **定位**：智能船厂钢材堆场 GIS+BIM 数字孪生与三维作业指导书系统（个人学习、转岗作品与公开技术视频演示项目）。
- **脱敏铁律**：严禁引入任何外部商业项目源码、真实客户名称、真实船号或内部密钥。所有演示数据均使用公开造船规范（如 `CCS-A`、`CCS-AH36`、`CCS-DH36`、`CCS-EH36`）及虚构船号（`H8001`、`H8002`、`H8003`）。

## 2. 目录结构与职责边界
- `backend/`：`.NET 8` Web API 服务端（分层对齐三层习惯：`SteelYard3D.Entity`、`SteelYard3D.DAL`、`SteelYard3D.BLL`、`SteelYard3D.Api`、`SteelYard3D.Tests`），使用 `Microsoft.Data.Sqlite` 零配置单文件库，启动时自动建表并按确定性随机种子生成演示数据。
  - 默认监听端口：`http://localhost:5180`（开启本地开发 CORS）。
- `frontend/`：`Vite + TypeScript + Vue 3 + Three.js` 前端工程。
  - `frontend/src/core3d/`：**纯 TypeScript 面向对象三维引擎内核**，严禁混入 Vue 响应式 API 或 DOM 样式逻辑，所有核心图形类与矩阵计算必须包含清晰的中文图形学原理注释，便于 C# 开发者学习。
  - `frontend/src/bridge/`：桌面端 `WebView2` 宿主双向通信桥接层（无宿主环境下优雅降级为浏览器控制台事件）。
  - `frontend/src/ui/` 与 `frontend/src/api/`：数字孪生 HUD 大屏薄壳与强类型接口层。
  - 默认开发端口：`http://localhost:5173`（Vite 代理 `/api` 至 `http://localhost:5180`）。
- `docs/study-notes/`：每期配套的《图形学与算法面试通关讲义》。

## 3. 全局空间坐标系约定（严禁改动）
- 采用 Three.js 右手米制坐标系（`1 unit = 1m`）：
  - `X 轴`：堆场跨间长度方向（龙门吊大车方向，向东为正）
  - `Y 轴`：垂直地面向上（堆叠高度方向，地面 `Y = 0`）
  - `Z 轴`：堆场跨度宽度方向（龙门吊小车方向，向南为正）
- 数据库钢板尺寸字段（`lengthMm`、`widthMm`、`thicknessMm`）单位为毫米 `mm`，三维渲染层统一按 `0.001` 换算为米 `m`。

## 4. 常用构建与验证命令
> 本机 `.NET 8 SDK` 安装在 `C:\Users\16098\.dotnet\dotnet.exe`（Git Bash 下为 `/c/Users/16098/.dotnet/dotnet.exe`），请显式调用该路径以避免命中系统目录旧版运行时。

- **后端编译**：`"C:\Users\16098\.dotnet\dotnet.exe" build backend/SteelYard3D.sln --no-restore`
- **后端单测**：`"C:\Users\16098\.dotnet\dotnet.exe" test backend/SteelYard3D.sln --no-restore`
- **后端启动**：`"C:\Users\16098\.dotnet\dotnet.exe" run --project backend/SteelYard3D.Api --no-restore --urls http://localhost:5180`
- **前端类型检查与构建**：`npm --prefix frontend run build`
- **前端单测**：`npm --prefix frontend run test -- --run`
- **前端开发启动**：`npm --prefix frontend run dev`
