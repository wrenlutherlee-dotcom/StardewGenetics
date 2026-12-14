The first production build failed with CS0246 in LineageText because it referenced legacy FamilyNode. Exclude only that legacy presentation adapter in production builds; retain its regression tests in default builds. ContractLineageText uses the authoritative LineageNode. Rebuild required.

首次生产构建因 LineageText 引用旧 FamilyNode 出现 CS0246。生产构建仅排除旧展示适配器，默认构建保留原回归测试。新增基于权威 LineageNode 的展示适配器，待重新编译验证。
