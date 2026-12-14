# JSON content packs / JSON 内容包

FormatVersion 1, OwnerId, Version (numeric System.Version), Dependencies (owner IDs), and optional arrays Schemas, Species, Effects, Development, Reproduction, Mutations, Interactions, Traits, Dosage, Carriers, Recipes. JSON property names are case-insensitive; enum names are accepted. The host supplies the authenticated owner ID separately. Dependencies are topologically sorted, and registration proceeds by definition category across packs. Errors include owner, category, index and code. A failed load never returns the partially registered candidate runtime.

格式版本 1，OwnerId、Version（数字版本）、Dependencies（所有者 ID），以及可选数组 Schemas、Species、Effects、Development、Reproduction、Mutations、Interactions、Traits、Dosage、Carriers、Recipes。JSON 属性名不区分大小写，枚举支持名称。宿主单独提供已确认的所有者 ID。依赖拓扑排序，按定义类别跨包注册。错误包含所有者、类别、索引及错误码。加载失败不返回部分注册的候选运行时。

Minimal manifest / 最小清单：

```json
{
  "FormatVersion": 1,
  "OwnerId": "Author.Plants",
  "Version": "1.0.0",
  "Dependencies": []
}
```

Alpha limitations: no dependency version ranges, file discovery, localization assets, unknown-property rejection, cross-pack reference enforcement, custom runtime injection or hot reload. Uses existing DTOs, not a frozen JSON schema. Malformed nested definitions need further adversarial validation. Tests added but not executed.

Alpha 限制：尚无依赖版本范围、文件发现、本地化资源、未知属性拒绝、跨包引用强制校验、自定义运行时注入或热重载。复用现有 DTO，非冻结 JSON Schema。嵌套异常定义仍需加强验证。已添加测试但未执行。
