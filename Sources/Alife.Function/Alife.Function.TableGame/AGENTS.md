# 桌游协作

- 主代理负责大厅、公共基类、共享资源、项目文件和集成验证。每款游戏交给独立子代理，修改范围限于自己的 `Games/<Game>/` 和专属资源。公共改动由主代理统一处理。
- 角色只启用「桌游中心」这一个模块。各游戏的操作类继承 `TableGameActions`，不单独声明 `[Module]`。界面通过 `[TableGame]` 注册，不在大厅维护游戏清单。
- 在本目录运行 `./BuildGame.ps1 Xiangqi` 或 `./BuildGame.ps1 Doudizhu`，参数使用游戏目录名。单游戏构建包含大厅和公共代码，产物在仓库的 `Outputs/TableGame/<Game>/`，不会改变客户端扫描的源码和 Razor 生成文件。
- 集成前在本目录运行 `dotnet build`，使用完整插件验证注册、重载和游戏切换。Release 始终编译全部游戏。
