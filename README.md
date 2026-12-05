# 幻影伙伴 · Terraria 原版单人适配

本项目适用于 **Windows Steam 原版《泰拉瑞亚》1.4.6.2 的单人游戏**。安装器通过差分补丁修改本机的 `Terraria.exe`，使原版客户端加载伙伴插件。安装后直接从 Steam 启动 Terraria 即可，无需 tModLoader。伙伴功能仅在单人世界启用。

你可以召唤最多三名 AI 伙伴。每名伙伴都有自己的装备、背包和生命值，可以跟随、驻守或主动接敌。

相关代码由Codex编写。

**玩法参考**：[MoreAIPlayer 幻影伙伴（tModLoader · Steam 创意工坊）](https://steamcommunity.com/sharedfiles/filedetails/?id=3772048315)。感谢原模组带来的灵感。本项目通过原版客户端补丁实现伙伴功能。

## 下载与安装

1. 在本仓库点击 **Code → Download ZIP**，解压后打开 **安装包** 文件夹。安装包包含原版程序差分、加载器和伙伴插件。
2. 在 Steam 库中右键 Terraria，选择「管理 → 浏览本地文件」，找到含有 `Terraria.exe` 的目录，然后退出游戏。
3. 若目录是 `E:\SteamLibrary\steamapps\common\Terraria`，双击 `安装.cmd`。其他路径请在刚解压的 **安装包** 文件夹打开 PowerShell，运行下方命令，将游戏路径替换成自己的。

   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\Setup.ps1" -Game "D:\SteamLibrary\steamapps\common\Terraria"
   ```

安装成功后，从 Steam 启动 **Terraria** 并进入单人世界。安装器会校验游戏版本并保存原版 EXE，用于卸载还原。若游戏已更新或 EXE 已被其他补丁改写，请先查看版本说明。[完整安装、升级与卸载说明](使用说明.md)

## 召唤第一名伙伴

- 按 Enter 输入 `/ph summon 1` 召唤幻影 1，再输入 `/ph gear 1` 打开装备面板。先点自己背包里的物品，再点伙伴的目标格。
- 把火枪放进主武器格，把子弹和备用剑放进伙伴背包。伙伴会比较可用武器的单击伤害，打空后可换剑，补弹后重新选择。
- 治疗药水和魔力药水也放进伙伴背包。半血时伙伴会尝试治疗，战斗中缺蓝时会按武器需要补蓝。倒下的伙伴会在倒计时结束后复活。
- 输入 `/ph kit` 领取快捷操作用书。手持书按 **Alt + 右键** 召唤，手持魔法书按 **Alt + 左键** 打开装备面板。

完整指令、快捷键、装备箱和存档位置见[使用说明](使用说明.md)。补丁入口、AI、弹幕归属及构建发布流程见[代码实现说明](代码实现说明.md)。
