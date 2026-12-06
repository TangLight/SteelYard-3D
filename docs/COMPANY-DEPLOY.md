# 公司电脑部署与钢材三库双向联动配置指南

本文档说明如何在公司办公/开发电脑上从 GitHub 拉取本项目，并通过一份本地私有配置文件直连公司钢材系统的 **SQL Server 三大数据库**（主库存库、取材 BOM 库、基础信息库），实现与原钢材系统的双向实时联动。

---

## 一、 前置环境（只需装一次）

确保公司电脑已安装以下两项（若已有可跳过）：
1. **Node.js**（v18 及以上）
2. **.NET 8 SDK**

首次拉取代码并安装前后端依赖：
```powershell
git clone https://github.com/TangLight/SteelYard-3D.git
cd SteelYard-3D
dotnet restore backend/SteelYard3D.sln
npm --prefix frontend install
```

---

## 二、 数据库连接与三库改名配置（最核心一步）

### 1. 配置文件放在哪？
在目录 **`backend/SteelYard3D.Api/`** 下：
1. 找到模板文件 **`appsettings.Local.example.json`**；
2. 复制一份并重命名为 **`appsettings.Local.json`**（该文件名已写入 `.gitignore`，**永远不会被提交上传到 GitHub**，可放心填写内网数据库地址与账号密码）。

### 2. `appsettings.Local.json` 完整配置示例与说明

```json
{
  "Database": {
    "Provider": "SqlServer",
    "AllowWriteBack": false,
    "AutoSyncIntervalSeconds": 3,
    "UseProcPlateMove": true,
    "Connections": {
      "SteelManagement": "Server=你的数据库IP;Database=SteelManagement;User Id=账号;Password=密码;TrustServerCertificate=True;Encrypt=False;Connection Timeout=30;",
      "SteelBOM": "",
      "ASSBasic": ""
    },
    "DatabaseNames": {
      "SteelManagement": "SteelManagement",
      "SteelBOM": "SteelBOM",
      "ASSBasic": "ASS_Basic"
    },
    "Filters": {
      "RequireIsValid": true,
      "ExcludedStatuses": ["出库", "已出库", "已切割", "已切割完"]
    }
  }
}
```

### 3. 常见现场场景怎么改配置？

- **场景 A：三个数据库在同一个 SQL Server 实例上，只是库名改了**（例如测试环境叫 `SM_Test`、`BOM_Test`、`Basic_Test`）
  - `Connections.SteelManagement` 填测试服连接串（`Connections.SteelBOM` 和 `Connections.ASSBasic` 留空 `""` 即可，会自动复用主连接跨库查询）；
  - 直接修改 `DatabaseNames` 下的三个名字为现场实际库名：
    ```json
    "DatabaseNames": {
      "SteelManagement": "SM_Test",
      "SteelBOM": "BOM_Test",
      "ASSBasic": "Basic_Test"
    }
    ```
- **场景 B：三个数据库分布在不同 IP 的服务器上**
  - 分别把 `Connections.SteelManagement`、`Connections.SteelBOM`、`Connections.ASSBasic` 填上各自服务器的完整连接串即可，后端会自动分别查询并在内存中完成关联。
- **场景 C：如何开启“三维移垛写回数据库”（真双向联动）？**
  - 初次连公司库验证读取时，建议保持 `"AllowWriteBack": false`（只读安全锁，防止误改生产库）；
  - 确认连接的是**测试库**后，将 `"AllowWriteBack"` 改为 **`true`**：
    - 当 `"UseProcPlateMove": true` 时，三维界面执行移垛会直接调用原钢材系统存储过程 `[dbo].[Proc_PlateMove]`，与原系统移垛逻辑 100% 一致；
    - 若测试库未建该存储过程，后端会自动降级为事务更新 `SteelINV`（含原垛上方钢板层号自动减 1）并写入 `HistoryMove` 移库历史表。

---

## 三、 启动与验证双向联动

1. 双击根目录 **`start-dev.bat`**（或在两个终端分别启动 `backend` 与 `frontend`），浏览器自动打开 `http://localhost:5173`。
2. 观察页面顶部徽章变为绿色的 **「SQL Server 实时库联动中」**。
3. **验证正向联动（原系统 → 三维）**：在原钢材系统客户端中对某张钢板执行入库、移垛或出库，无需刷新网页，**3 秒内**三维堆场自动同步钢板最新库位与层高。
4. **验证反向联动（三维 → 原系统）**：在三维场景点选一张钢板 → 在右侧抽屉点击 **「在三维场景点选目标堆位」** → 点击另一个堆位并确认移垛 → 打开原钢材系统客户端的「钢板现况查询 / 移动历史查询」，即可看到该钢板的新 `BAY-AREA-LOCATION-LAYER` 与新增的移垛记录。
