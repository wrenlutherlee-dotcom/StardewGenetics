# Chromosome editing / 染色体编辑

Registered cut/delete select one whole homolog by chromosome number and zero-based index. Insert appends a donor's complete chromosome copies, requires matching schema and explicit donor source exemption. All linked loci retain order. The implementation follows the existing whole-chromosome algorithm but operates directly on the new contract. Incomplete phase is rejected conservatively.

注册的剪切/删除按染色体编号及零基索引选择整条同源副本。插入追加供体完整染色体副本，要求结构一致及显式供体来源豁免。连锁位点保持顺序。沿用旧整条染色体算法思路，直接操作新契约；保守拒绝不完整相位。

Cut returns selected material only; source consumption is recipe policy. Copy/cut do not implicitly grant source exemption in the new prototype. Donor provenance, abnormality recalculation, partial locus editing, multi-selection, induction, transaction and build verification remain pending. No preview files changed.

剪切只返回选中材料；原材料消耗由配方决定。新原型复制/剪切不自动授予来源豁免。供体来源记录、异常重算、局部位点编辑、多选、诱导、事务及编译验证待补。未修改预览版文件。
