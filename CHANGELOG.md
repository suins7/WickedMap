# 更新记录 / Changelog

## 0.2.1（2026-12-29）

- 新增：路线导航重新加入，画出去任务目标的路线并显示路程
- 改进：优先走宽的路，尽量绕开梯子、攀爬、跳下和窄路
- 改进：按游戏里角色真实的碰撞规则重算能走的路，圣城正门等处不再绕路
- 修复：路线跟不上玩家位置。现在路线会一直连着玩家，走偏后自动重算
- 新增：设置里可以关闭路线，只用箭头

*English*
- Added: route navigation is back, showing a route to the quest target and the walking distance
- Improved: routes prefer wide paths and avoid ladders, climbing, drops and narrow gaps
- Improved: walkable paths were recalculated with the character's real collision rules, so routes no longer detour around places such as the main gate of Sacrament
- Fixed: the route lagged behind the player. It now stays attached and recalculates when you leave it
- Added: a setting to turn the route off and use only the arrow

## 0.1.19（2026-12-28）

- 改进：任务指引改为用一个箭头指向目标，并显示直线距离，以及目标比你高或低多少米
- 移除：0.1.7 加入的路线导航。路线还不够准确，等以后的大版本再加回来
- 改进：下载包更小

*English*
- Improved: quest guidance is now a single arrow pointing to the target, with straight-line distance and height difference
- Removed: the route navigation added in 0.1.7. It was not accurate enough and is planned to return in a later major version
- Improved: smaller download

## 0.1.18（2026-12-28）

- 改进：图标说明显示在小地图外面，不再挡住地图
- 新增：可以设置说明显示在上方、下方、左侧或右侧，屏幕放不下时自动换边

*English*
- Improved: icon descriptions now appear outside the minimap instead of covering it
- Added: choose whether descriptions appear above, below, left or right. The side switches automatically when there is no room

## 0.1.17（2026-12-28）

- 修复：锁定小地图后，鼠标停在图标上不显示说明

*English*
- Fixed: icon descriptions did not appear while the minimap was locked

## 0.1.16（2026-12-28）

- 新增：点“任务”图标可以选择“不指引任务”
- 修复：路线计算可能重复运行

*English*
- Added: a "no guidance" choice (不指引任务) in the quest list
- Fixed: route calculations could overlap

## 0.1.15（2026-12-28）

- 改进：按人物能走、能爬、能跳的地方重新计算任务路线

*English*
- Improved: quest routes were recalculated from where the character can walk, climb and drop

## 0.1.14（2026-12-28）

- 新增：发布悬赏的人物使用单独的“赏”图标，不再当成商人；有悬赏可接时带标记
- 修复：接了任务后，地图上仍然显示“接”
- 修复：把还不能接的任务显示为可接

*English*
- Added: bounty givers have their own icon instead of the merchant icon, with a mark when a bounty is available
- Fixed: quests still showed as available after you accepted them
- Fixed: some quests showed as available too early

## 0.1.13（2026-12-28）

- 新增：小地图旁边的“任务”图标，点开可以选择要指引的任务
- 新增：鼠标在小地图上操作时，不会同时在游戏里攻击（可以关掉）

*English*
- Added: a quest icon beside the minimap to choose which quest to follow
- Added: using the mouse on the minimap no longer triggers actions in the game (optional)

## 0.1.12（2026-12-28）

- 修复：任务指引在游戏里不显示

*English*
- Fixed: quest guidance did not appear in the game

## 0.1.11（2026-12-28）

- 新增：从 GitHub 检查更新，点一下即可更新并重新启动；也可以设为自动安装

*English*
- Added: update checks through GitHub, with one-click update and restart. Automatic installation is optional

## 0.1.10（2026-12-28）

- 修复：部分商人没有显示在地图上

*English*
- Fixed: some merchants were missing from the map

## 0.1.9（2026-12-28）

- 新增：显示钥匙的位置，并说明钥匙能开哪扇门、是否已经拿到或用掉

*English*
- Added: key locations, including which door each key opens and whether you already have or used it

## 0.1.8（2026-12-28）

- 新增：根据存档里的任务和机关状态判断门是否已经打开

*English*
- Added: detects whether doors are open from quest and mechanism states in the save

## 0.1.7（2026-12-28）

- 新增：显示当前任务的目标点和路线

*English*
- Added: targets and routes for current quests

## 0.1.6（2026-12-28）

- 改进：整个软件只有一个 `WickedMap.exe`，运行时不生成其他文件
- 改进：设置和采集记录改存到注册表。第一次运行时，会自动读取同一文件夹里旧版的 `settings.json`
- 新增：设置最下方可以清除全部设置并退出

*English*
- Improved: the whole tool is now a single `WickedMap.exe` and creates no other files
- Improved: settings and collected points are stored in the registry. An old `settings.json` in the same folder is imported on first run
- Added: a button at the bottom of settings erases all settings and exits

## 0.1.5（2026-12-28）

- 新增：切出或最小化游戏时自动隐藏小地图，切回后恢复显示
- 新增：退出游戏后自动关闭小地图
- 以上两项都可以在设置的“跟随游戏”里关闭

*English*
- Added: the minimap hides when you switch away from or minimize the game, and returns when you switch back
- Added: the minimap closes after the game exits
- Both can be turned off in settings

