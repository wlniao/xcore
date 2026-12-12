# xcore
Wlniao.Tasker for .NET CORE

## License
![GitHub License](https://img.shields.io/github/license/wlniao/xcore)  
![Package Version](https://img.shields.io/nuget/v/Wlniao.Tasker) 
![Pull Count](https://img.shields.io/nuget/dt/Wlniao.Tasker) 

## Add Package
```
dotnet add package Wlniao.Tasker
```

## AI 技能

本包自 10.0.11 起附带 `skills/wlniao-tasker/SKILL.md`，说明 `Trigger()` / `Subscribe()` 常驻循环与 `Caching.Redis` 懒连接的区别、Redis 错误日志节流和 MQTT 注意事项。随包版本分发，可用 `dotnet-inspect` 发现、`dotnet-package-skills install` 入仓到 `.agents/skills/`。关键语义、配置与反例已内嵌到技能正文；仓库里的 `Reference/Wlniao/Wlniao.Tasker.md` 仅给老工具兜底，不再随包分发。