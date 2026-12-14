# Test boundary / 测试边界

The original test suite remains unchanged. The standalone suite excludes the Base-only album test and the album assertions in the mixed schema-compatibility test; all lineage, snapshot and harvest assertions remain. No Base classes are copied into Core to satisfy tests. New regression tests cover display metadata independence and legacy asexual policy. Build and test commands are in README. Execution is pending: the current environment has no dotnet SDK. Do not treat source inspection as a passing test.

原测试工程保持不变。独立测试工程不包含纯 Base 品种登记测试，混合兼容性测试仅分离登记断言，保留家系、快照、收获断言。不为满足测试而复制 Base 类。新增显示元数据独立性及旧无性规则回归测试。当前环境无 dotnet SDK，尚未执行编译和测试，不能将静态检查视为通过。

Next: define explicit species reproduction capabilities with legacy fallback, separate sexual compatibility from game pollination scheduling, then generalize trait evaluation. Preserve legacy defaults and fingerprints; introduce new rule contracts only with dedicated regression coverage.

下一步：定义物种生殖能力并保留旧配置回退，将有性兼容性与游戏授粉调度分离，再通用化性状表达。保留旧默认行为与指纹，新规则契约必须有独立回归覆盖。
