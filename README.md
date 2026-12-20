# 东方夜雀食堂 · 单机营业小帮手

这套工具最早只想解决一件小事：存到第 16 个普通档时，不必挑一个旧档覆盖。后来又加了白天补库存、开店前配菜单，以及晚上帮忙接单的功能。三个插件各管一件事，只装自己用得上的就行。

| 我想做什么 | 用哪个插件 |
| --- | --- |
| 多留几个剧情分支档 | [普通存档扩容](NormalSaveSlots/)把普通档从 15 槽增至 20 槽，不改肉鸽，也不改写磁盘上的游戏程序。游戏版本指纹不符时不会启用。 |
| 不想反复刷食材 | [库存控制台](PantryConsole/)按游戏已加载的物品清单分批补货。每种增加 1 至 300 份，由你定；拿到成品不等于学会菜谱。 |
| 开店时少跑几趟 | [营业助手](ServicePlanner/)能推荐菜单、看稀客订单配餐、帮伙伴补普客单。可以只看建议，不让它接管角色。 |

## 第一次开店怎么用

按 `/` 打开 MetaMystia 控制台。建议用一个备份过的普通档试第一晚：

1. **白天自由活动时**，输入 `/mi-ingredients 5`，每种食材会增加 5 份。`/mi-drinks 5` 和 `/mi-dishes 5` 分别补酒水和成品。等控制台提示完成再切场景。
2. **选好地点、进入菜谱页后**，输入 `/mi-menu`。助手按当地普客的购买力和口味填菜谱、酒单，锁定的任务菜会留下；厨具仍由你选。
3. **正式营业后**，用 `/mi-auto suggest` 看第一桌稀客的建议。想让助手动手就输入 `/mi-auto on`，要接过角色就用 `/mi-auto off`。已经开火的锅和已经投出去的菜不会撤回。

稀客有单时优先。有合适的现货就上，需要时才加料现做。未满好感的客人会留些预算给下一轮；满好感后，预算充足才挑较贵的组合。指定试吃任务优先保证菜没送错，即使任务要的就是黑暗物质。预算和评价都是估算，最后以游戏结算为准。

## 其他常用开关

| 指令 | 什么时候用 |
| --- | --- |
| `/mi-quickcook on` | 普通营业时给新开的锅提速，烹饪耗时变为原来的 40%。 |
| `/mi-throw on`、`/mi-tray` | 前者在当晚维持主角远投，禁投的桌仍要走过去；后者检查并扩充实际托盘至 13 格。 |
| `/mi-rice-add 50`、`/mi-rice on` | 白天补 50 个原味饭团；当晚菜单只放饭团，再开饭团专场。 |
| `/mi-penalty on` | 专门尝试触发稀客惩罚符卡，可能掉好感或损失收入。它和普通自动经营、饭团专场互斥。 |
| `/mi-repel-normal on` | 只送走已落座、已有可见订单、且游戏允许驱离的普客。发起次数不等于成就计数。 |
| `/mi-log on` | 在本机 `ServicePlanner/经营记录` 采样可见订单，不需要同时开自动经营。日志不是完整账单，也不代表最终评价。 |

带 `on` 的开关都可以用 `off` 关闭，用 `status` 查看状态。普通调度也支持已正式开始的离线试炼和比赛；不要在联机、肉鸽或剧情里使用这些工具。本项目不提供跳剧情或直接解锁成就的指令。

## 编译、安装和回滚

这是源码仓库，不附游戏或模组框架。适配环境为 Windows x64、Steam 游戏构建 `23158340`、BepInEx `6.0.0-be.793`、MetaMystia `0.32.0`。营业助手版本为 `1.11.1`。新版本游戏未验证。

先正常启动一次装好框架和 MetaMystia 的游戏，让 BepInEx 生成 `interop`，然后退出。备份普通存档目录（游戏自带的“存档 ~ SaveData”快捷方式可定位）和准备替换的插件 DLL。安装 .NET SDK 后，在仓库根目录用 PowerShell 运行：

```powershell
$game = Read-Host '请输入游戏安装目录的完整路径'
.\ServicePlanner\build.ps1 -GameRoot $game -Module ServicePlanner
```

默认只编译并打印 DLL 路径。确认后，在同一命令末尾加 `-Install` 才会复制 DLL 到 `BepInEx/plugins`。把 `-Module` 后的名字换成 `PantryConsole` 或 `NormalSaveSlots` 就能分别编译另两个插件。使用 `/mi-menu` 还要把本仓库的 `ServicePlanner/izakaya-data.zip` 放到**游戏目录**下的相同相对路径。

停用时退出游戏，把对应 DLL 移出 `BepInEx` 即可，不必动 MetaMystia。已经存盘的库存不会随卸载减少。撤下扩容插件前，先备份所有普通档，尤其是编号 15 至 19 的扩展档；不要为了恢复 15 槽而删除它们。

## 代码从哪里看

游戏里实际用的是 C#：[读取订单和库存](ServicePlanner/LiveSnapshot.cs)、[挑选菜酒](ServicePlanner/RevenuePlanner.cs)、[安排接单和烹饪](ServicePlanner/LiveService.cs)、[核对桌号并送达](ServicePlanner/Delivery.cs)。Python 是早期策略的离线模拟和日志分析工具，实际营业不会每单启动 Python。

不装游戏也能试旧策略：在 `ServicePlanner` 目录用 Python 3.10+ 运行 `python -B demo.py`，或用 `python -B -m unittest discover -v` 跑 Python 测试。当前 C# 策略的检查在 [tests](ServicePlanner/tests/)；离线测试不能代替实际开店。

离线图鉴来自 [izakaya.cc](https://izakaya.cc/) 的[固定版本源码](https://github.com/AnYiEE/touhou-mystia-izakaya-assistant/tree/477b3ae747306773ca279d2a7ea98239aa1ca6f0)。数据包附上游原始记录、校验清单和 AGPL-3.0 许可证；`cache.py` 可配合 Node.js、npm 和 TypeScript 重建。仓库不包含玩家存档、真实营业记录或游戏程序集。
