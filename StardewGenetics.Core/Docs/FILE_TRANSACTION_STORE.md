# File transaction store / 文件事务存储

The optional single-host adapter holds an exclusive lock-file handle, validates existing checkpoints and writes a same-directory temporary file with Flush(true) before replacing the destination. In-memory state changes only after replacement succeeds. Corrupt or foreign checkpoints are rejected without overwrite. The host chooses the path and owns lifecycle and backups. Filesystem rename semantics and directory metadata durability vary; this is not a guarantee against power loss on all filesystems. External writers, network filesystems, game inventory atomicity and recovery of abandoned temporary files are outside this adapter.

可选单宿主适配器持有独占锁文件句柄，验证现有检查点，写入同目录临时文件并 Flush(true) 后替换目标。替换成功才更新内存状态。损坏或其他存档的检查点拒绝覆盖。宿主负责路径、生命周期和备份。文件系统重命名语义及目录元数据持久性存在差异，不保证所有文件系统断电安全。外部写入者、网络文件系统、游戏库存原子性及遗留临时文件恢复不属于本适配器。
