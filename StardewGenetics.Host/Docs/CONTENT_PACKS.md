# Content discovery / 内容包发现

Create a SMAPI content pack with a unique manifest ID and ContentPackFor.UniqueID = StardewGenetics.Host. Place genetics.json beside manifest.json. Its OwnerId must exactly match the manifest UniqueID. FormatVersion is 1; Version is a numeric version string such as 0.1.0. Dependencies lists genetic pack owner IDs, not arbitrary SMAPI mods. The core validates all declarations and dependencies before activation; missing files or invalid packs block startup. No hot reload or code extension registration yet.

创建 SMAPI 内容包，设置独立 manifest ID，ContentPackFor.UniqueID 指向 StardewGenetics.Host，并在同目录放置 genetics.json。OwnerId 必须与 manifest UniqueID 完全一致，FormatVersion 为 1，Version 使用如 0.1.0 的数字版本字符串。Dependencies 为遗传内容包所有者 ID，不是任意 SMAPI 模组。核心统一校验声明和依赖，缺失文件或无效内容包阻止启动。暂不支持热加载及代码拓展注册。
