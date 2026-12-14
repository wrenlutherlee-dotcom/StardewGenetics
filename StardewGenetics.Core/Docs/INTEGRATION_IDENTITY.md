# Integration identity audit / 集成身份审查

MaterialId is included in request fingerprint v2, preventing reuse of a cached calculation for a different tracked material with identical genetics. Copy creates an untracked product and records source material ID; source remains unchanged. Blank non-null material IDs are rejected.

请求指纹升级至 v2，包含 MaterialId，避免不同材料具有相同遗传信息时错误复用计算结果。复制生成未登记产物并记录来源材料 ID，原材料不变。拒绝非 null 的空白材料 ID。

Static review only. SDK absent in current environment. Existing root workflows are unchanged and do not establish standalone core test success. Run dotnet test StardewGenetics.Core/Tests/StardewGenetics.Core.Tests.csproj before further expansion. Other engineering outputs still require explicit identity/consumption audit.

仅静态审查。当前环境缺少 SDK。原根目录工作流未修改，不能证明独立核心测试成功。继续扩展前执行上述测试。其他工程产物仍需明确身份与消耗审查。
