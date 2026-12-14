# Independent build CI / 独立构建 CI

The genetics-core-production-build job compiles the core with IncludeLegacyReference=false. It is a separate mandatory workflow job (no continue-on-error), not a replacement for either existing test job. It verifies compilation only; legacy-free runtime tests and packaging remain pending. Branch protection is not modified.

新增 genetics-core-production-build 独立任务，使用 IncludeLegacyReference=false 编译核心。不忽略失败，不替代已有两个测试任务。仅验证编译，独立运行时测试及打包仍待完成。本次不修改分支保护设置。
