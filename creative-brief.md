# SteelYard-3D 顶层产品策划与技术架构蓝图（Carbon 定调版）

> **项目定位**：面向「江苏现代造船 · BIM三维开发工程师（12-20K·13薪）」内部转岗与工业软件短视频创作的标杆级实战项目  
> **一句话目标**：用 100% 脱敏独立代码，打造一套**「智能船厂钢材堆场 GIS+BIM 数字孪生与三维作业指导书系统」**，后端完全贴合公司现有 C# 分层习惯，前端把 Three.js 图形核心封装成类 C# 面向对象结构，让你边做边吃透三维考点、每完结一期就能发一条高质量技术视频。

---

## 一、 现有项目摸底结论与“神似但零泄密”架构对齐

### 1. 现有钢材系统（SM）架构特征（只读摸底）
- **工程分层**：采用经典 `Entity`（实体与枚举）→ `DAL`（数据访问）→ `BLL`（`*Ser.cs` 业务逻辑）+ `SMService`（现代 Web 服务端：含 `Controllers`、`RequestModels`、`ResponseModels`、`Service`）。
- **核心业务主线**：
  - **仓储物流线（SMLib）**：预入库 → 现况查询 → 钢板分料规划 → 预处理（抛丸喷漆） → 出库 → 余料入库。
  - **设计物量线（SteelBOMLib）**：钢板计划 → 钢板取材（套料） → 钢板/型材余料 → **加工 WO（工单）管理**。
- **客户端形态**：传统端为 WinForms + DevExpress（`XtraForm`），服务端已具备 WebAPI 化基础。

### 2. 本项目合规隔离红线（发公开视频必守）
1. **零源码复用**：在 `f:\SteelYard-3D` 从零独立编写，绝不复制原项目任何 `.cs` 文件、SQL 脚本、图标或内部配置。
2. **零真实业务数据**：全部使用中国船级社公开钢级标准（如 `CCS-A`、`CCS-AH36`、`CCS-DH36`、`CCS-EH36`）与纯虚构船号（如 `H8001 万箱集装箱船`、`H8002 LNG 双燃料船`）、虚构分段号（`B101`、`D203`）。
3. **架构习惯无缝亲切**：后端保持公司团队最眼熟的 `Entity` / `DAL` / `BLL(Ser)` / `Controllers + RequestModels + ResponseModels` 命名与职责划分；同时预留 **WinForms `WebView2` 双向通信桥接接口**（面试时可直接向领导演示：这套 Web 三维页面只需 10 行代码就能嵌进现有的 DevExpress `XtraForm` 窗体里，实现表格点选一行、三维堆场立刻定位高亮）。

---

## 二、 为什么这么设计对“几年没写前端的 C# 开发”最友好？

1. **语言零隔阂**：前端统一使用 **`TypeScript`**（与 C# 出自同一位总设计师），全部采用 `class`、`interface`、枚举和强类型写法，阅读体验跟写 C# 几乎一致。
2. **界面与三维彻底解耦（你只学最值钱的部分）**：
   - `frontend/src/ui/`（网页布局、按钮、图表样式）：全部交给前端 AI 主力（MiniMax-M4）包办，你**不需要花一分钟调 CSS 样式**。
   - `frontend/src/core3d/`（纯三维引擎内核）：不掺杂任何网页框架语法，纯面向对象封装（场景管理器、GIS 图层、万张钢板实例化渲染器、射线拾取器、龙门吊动画器、作业指导书播放器）。每个核心类都配中文图形学原理解析注释，你只需要重点读懂这一层 + C# 算法层，就能在面试中对答如流。

---

## 三、 四期通关路线图（精准踩死 JD 全部考点 + 4 期短视频脚本）

| 期数 | 里程碑名称 | 命中的招聘 JD 考点 | 你重点掌握的图形/算法硬核点 | 短视频选题（B站/抖音） |
| :--- | :--- | :--- | :--- | :--- |
| **M1（首期开工）** | **船厂 GIS+BIM 堆场底座与万张钢板丝滑渲染** | 要求 2（GIS+BIM+可视化）<br>要求 3（Three.js 引擎） | 1. 三维坐标系与相机矩阵变换<br>2. GeoJSON 厂区地图映射三维地面<br>3. `InstancedMesh` GPU 实例化渲染万张钢板稳 60 帧<br>4. 射线拾取（Raycasting）与三维空间测距 | 《造船后端转三维第1期：C# + Three.js 在网页丝滑渲染 10000 张船用钢板》 |
| **M2** | **智能倒垛寻优算法 + 电磁龙门吊避障仿真** | 要求 1（图形学算法与较好算法基础） | 1. C# 启发式最少翻板（倒垛）寻优算法<br>2. 三维包围盒（AABB）防碰撞检测<br>3. 龙门吊「大车-小车-电磁吸盘」三级父子矩阵联动动画 | 《压在最底下的船板怎么取？C# 倒垛寻优算法 + 电磁吊三维自动调度仿真》 |
| **M3** | **BIM/船体模型格式解析、轻量化与三维剖切** | 要求 4（常见模型、图层格式和处理经验） | 1. `glTF/GLB`、`OBJ`、`STL` 与轻量化 BIM 模型加载管线<br>2. `BufferGeometry` 顶点/法线结构与 Draco 压缩<br>3. BOM 零件树双向联动与六面剖切盒（Section Box） | 《工业三维必考题：船体分段模型轻量化解析、BOM 树联动与实时剖切》 |
| **M4（王牌收官）** | **加工工单（WO）套料切割与拼板「三维作业指导书」** | 隐藏高薪标签（**三维作业指导书**）+ 自定义着色器 | 1. 工序状态机与分步拆解动画时间轴<br>2. 爆炸图向量外扩算法与三维工艺气泡锚点<br>3. 母板切割分离、余料标绿回库、焊缝生长高亮 Shader | 《告别二维蓝图！我做了一套船体钢板下料拼装「三维作业指导书」》 |

---

## 四、 顶层目录规范与空间坐标约定（全局定死，四期通用）

### 1. 仓库目录结构
```text
f:\SteelYard-3D\
├── AGENTS.md                     # 项目构建命令与团队协作规范
├── creative-brief.md             # 本顶层架构蓝图
├── docs\
│   └── study-notes\              # 每期配套《C# 开发者的图形学面试通关讲义》
├── backend\                      # C# 后端（.NET 8 ASP.NET Core Web API + SQLite）
│   ├── SteelYard3D.sln
│   ├── SteelYard3D.Entity\       # 实体类与枚举（PlateEntity, BayEntity, WorkOrderEntity...）
│   ├── SteelYard3D.DAL\          # SQLite 数据访问与造船脱敏种子数据生成器
│   ├── SteelYard3D.BLL\          # 业务服务与核心算法（PlateSer, YardKpiSer, ReshuffleAlgoSer...）
│   ├── SteelYard3D.Api\          # Controllers, RequestModels, ResponseModels
│   └── SteelYard3D.Tests\        # xUnit 后端与算法单元测试
└── frontend\                     # 前端三维系统（Vite + TypeScript + Vue 3 薄壳 + Three.js）
    ├── src\
    │   ├── core3d\               # 【你的核心学习区】纯 TS 面向对象三维图形内核
    │   │   ├── YardSceneManager.ts       # 渲染循环、相机平滑飞跃、光照与性能监控
    │   │   ├── GisShipyardLayer.ts       # 船厂厂区 GeoJSON 图层三维化（码头/堆场/预处理/切割车间）
    │   │   ├── BimYardStructure.ts       # 堆场跨间钢结构、轨道、辊道、龙门吊静态/动态构件
    │   │   ├── PlateInstancedLayer.ts    # 万张钢板 GPU 实例化渲染、按状态/船号动态染色
    │   │   ├── RaycastPicker.ts          # 射线拾取与悬浮高亮框
    │   │   └── MeasureTool3D.ts          # 三维两点空间测距标尺
    │   ├── bridge\
    │   │   └── HostBridge.ts     # WebView2 桌面端宿主通信适配器（兼容未来嵌入 WinForms）
    │   ├── api\                  # 强类型后端接口调用层
    │   └── ui\                   # 数字孪生 HUD 大屏薄壳（由 MiniMax-M4 负责样式）
    └── tests\                    # Vitest 核心坐标与矩阵换算单测
```

### 2. 全局三维坐标系约定（前后端严格统一，严禁私自改动）
- **采用 Three.js 标准右手坐标系（单位：米 `m`）**：
  - `X 轴`：沿堆场跨间长度方向（龙门吊大车运行方向，向东为正，`0 ~ 240m`）
  - `Y 轴`：垂直地面向上（钢板堆叠高度与吊具升降方向，地面 `Y = 0`）
  - `Z 轴`：沿堆场跨度宽度方向（龙门吊小车运行方向，向南为正，`0 ~ 80m`）
- **尺寸单位换算**：造船业务数据库里钢板尺寸按行业惯例存**毫米 `mm`**（如长 `12000mm` × 宽 `2800mm` × 厚 `20mm`），进入三维引擎渲染时统一乘以 `0.001` 转为**米 `m`**（同时提供钢板厚度视觉放大系数开关 `thicknessScale: 1x | 3x`，解决真实 16mm 薄板在百米远景下像素过薄看不清的工业渲染痛点——这是非常地道的工业三维面试加分细节！）。

---

## 五、 第一期（M1）详细模块拆解、接口契约与分工方案

### 1. 模块分工表（待拍板后切回 Neon 并行派活）

| 模块编号 | 模块名称 | 负责角色 | 修改目录范围（互不重叠） |
| :--- | :--- | :--- | :--- |
| **M1-A** | C# 钢材堆场 WebAPI + SQLite 脱敏万级种子库 | **DeepSeek V4.1 Flash** (`ask-deepseek`) | `backend/**` |
| **M1-B** | `core3d` 三维内核（GIS 厂区 + BIM 堆场 + 万张钢板实例化 + 拾取测距） | **MiniMax-M4** (`ask-minimax`) | `frontend/src/core3d/**`、`frontend/src/bridge/**`、`frontend/tests/**` |
| **M1-C** | 工业数字孪生大屏 HUD 薄壳与筛选联动面板 | **MiniMax-M4** (`ask-minimax`) | `frontend/src/ui/**`、`frontend/src/api/**`、`frontend/src/App.vue` |
| **M1-D** | 前后端联调门禁测试 + 《M1 图形学原理与面试讲义》 | **日常总指挥（Gemini 4 Neon）** | `AGENTS.md`、`docs/study-notes/M1-graphics-guide.md` |

> **成本控制说明**：M1 属于基础架构与标准三维渲染底座，无高风险复杂算法，按团队规则通过本地全量编译单测门禁后由 Gemini 自查验收即可，**免调付费 GPT 终审**，把宝贵的 GPT 额度省给 M2 复杂算法与 M4 终审。

---

### 2. M1 前后端死契约（JSON 接口定义，双方严禁私改字段名）

#### 接口 1：获取船厂 GIS 功能分区图层
- **请求**：`GET /api/yard/gis-zones`
- **响应**（标准 GeoJSON `FeatureCollection`，局部平面米制坐标）：
```json
{
  "type": "FeatureCollection",
  "features": [
    {
      "type": "Feature",
      "properties": {
        "zoneId": "ZONE-YARD-A",
        "name": "一号智能钢板堆场",
        "category": "steel_yard",
        "height": 18.5,
        "Interactive": true
      },
      "geometry": {
        "type": "Polygon",
        "coordinates": [[[0, 0], [240, 0], [240, 80], [0, 80], [0, 0]]]
      }
    }
  ]
}
```
*(内置 5 个船厂典型区域：舾装/卸船码头、一号智能钢板堆场、钢板抛丸预处理车间、数控等离子切割车间、平面分段装焊车间)*

#### 接口 2：获取堆场跨间（Bay）与垛位网格定义
- **请求**：`GET /api/yard/bays`
- **响应**：
```json
{
  "code": 200,
  "data": [
    {
      "bayId": "BAY-01",
      "name": "A跨（中厚板区）",
      "originX": 10.0,
      "originZ": 8.0,
      "lengthX": 220.0,
      "widthZ": 30.0,
      "craneSpanZ": 32.0,
      "craneRailHeightY": 14.0,
      "piles": [
        {
          "pileId": "A-01-01",
          "row": 1,
          "col": 1,
          "centerX": 22.0,
          "centerZ": 14.0,
          "maxLayers": 18,
          "currentLayers": 12
        }
      ]
    }
  ]
}
```

#### 接口 3：批量获取在库钢板三维渲染列表（高性能精简结构）
- **请求**：`GET /api/plates?datasetSize=2000&shipNo=&grade=&status=`
  - `datasetSize`：支持传 `2000`（日常演示默认）或 `10000`（万张钢板实例化性能压测开关）
- **响应**：
```json
{
  "code": 200,
  "total": 2000,
  "data": [
    {
      "plateId": "PL-202606-0001",
      "plateNo": "P8001-AH36-001",
      "shipNo": "H8001",
      "blockNo": "B102",
      "grade": "CCS-AH36",
      "status": "InStock",
      "pileId": "A-01-01",
      "layerIndex": 1,
      "lengthMm": 12000,
      "widthMm": 2800,
      "thicknessMm": 20.0,
      "weightTons": 5.275,
      "posX": 22.0,
      "posY": 0.16,
      "posZ": 14.0
    }
  ]
}
```
- **`status` 枚举定死**：`PendingInspect`（待检-琥珀色）、`InStock`（在库合格-海蓝色）、`Pretreated`（已抛丸预处理-青绿色）、`ReservedWO`（工单锁定待出库-亮橙色）、`Remnant`（余料板-紫红色）。

#### 接口 4：获取单张钢板完整业务详情（点击拾取弹窗用）
- **请求**：`GET /api/plates/{plateId}`
- **响应**：返回除上述字段外的完整造船钢材履历：`heatNo`（炉批号）、`millName`（虚构钢厂名）、`stockInTime`（入库时间）、`pretreatTime`（预处理时间）、`workOrderNo`（关联加工工单 WO 号）、`nextProcess`（下道去向，如 `1#数控等离子切割线`）。

#### 接口 5：获取堆场顶部 KPI 实时看板汇总
- **请求**：`GET /api/yard/kpi?datasetSize=2000`
- **响应**：返回总张数、总吨位、垛位占用率、各船号用钢占比、各状态张数分布、今日预入库/预处理/出库节拍统计。

---

### 3. M1 逐条可查验收标准

1. **合规与脱敏门禁**：全仓代码搜索无任何原公司项目特有类名、无真实船厂/客户名，所有演示数据均由 `SteelYard3D.DAL` 随机种子算法生成且可复现。
2. **后端验收（M1-A）**：
   - `dotnet build` 零错误，`dotnet test` 单元测试全部通过（含垛位坐标生成不重叠校验、钢板堆叠 `posY` 累加高度精确性校验、筛选接口校验）。
   - 5 个 API 接口全部跑通，`datasetSize=10000` 时接口响应耗时 `< 300ms`。
3. **三维引擎核心验收（M1-B）**：
   - 首屏可看船厂 5 大 GIS 分区鸟瞰图，点击“一号智能钢板堆场”相机在 `1.2秒` 内平滑飞入堆场 BIM 厂房内部，亦可一键返回全厂鸟瞰。
   - 钢板渲染必须采用 `THREE.InstancedMesh`（禁止生成 10000 个独立 `Mesh`），切换至 `10000 张钢板压测模式` 时，浏览器帧率保持流畅、DrawCall 控制在极低水平，右上角实时显示 `FPS` 与 `DrawCalls` 指标（拍视频最有说服力的硬核证据！）。
   - 支持钢板厚度 `1x 真实比例 / 3x 增强观察比例` 一键切换，且切换时同垛钢板的 `Y` 向堆叠间隙自动重算，绝不穿模或悬空。
   - 鼠标悬停钢板显示高亮线框，左键点击精准拾取对应 `InstanceId` 并拉取右侧详情卡；开启“三维测距”工具可在任意两处点选生成三维连线与米制距离标注。
4. **前端界面与联调验收（M1-C & M1-D）**：
   - 顶部展示堆场 KPI 指标，左侧支持按虚构船号（`H8001`/`H8002`）、钢级、状态筛选——筛选时未命中钢板变为低透明暗灰幽灵态、命中钢板高亮醒目（一眼看清某条船的钢板分布在哪些垛位）。
   - 交付《M1 图形学原理与面试通关讲义》，用 C# 程序员听得懂的话讲透矩阵变换、`InstancedMesh` 与射线拾取源码位置。

---

## 六、 当前环境风险与开工前待拍板事项

### 1. 已查明的本机环境风险（重要！）
刚刚帮你实测了本机环境：
- `Node.js` 已安装（`v24.18.0`），前端三维环境**现成可用**；
- 本机 `C:\Program Files\dotnet` 下目前只有 `.NET 5/7` 运行时，**尚未安装 `.NET SDK`**（命令行暂时无法执行 `dotnet new` / `dotnet build`）。
  - **解决方案**：开工前装一个微软官方免费的 **`.NET 8 SDK`**（安装包约 200MB，2 分钟装完），既新又稳，命令行编译测试畅通无阻。

### 2. 需要你拍板的 3 件事（拍板后即可切回 Neon 正式开工）
1. **参考草图（按需）**：开工写代码前，需不需要我调用一次出图模型（`ask-ai --image`）给你生成 1 张「船厂 GIS+BIM 钢材堆场数字孪生界面效果图」先定视觉色调和镜头构图？还是省下出图额度，直接按深色工业数字孪生风（深海蓝黑底 + 青蓝科技边框 + 高对比度钢板状态色）开工？
2. **C# `.NET 8 SDK` 安装**：你方不方便装一下 `.NET 8 SDK`（或者让我通过 `winget` 帮你装，需你确认）？
3. **M1 范围确认**：上面定的 M1 第一期功能、接口和四期路线，有没有你想增删或调整的地方？
