using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace StardewGenetics.Core.Data
{
    public enum GameteExtractionMode
    {
        Random,         // 有放回随机提取
        Segregation     // 无放回随机分离
    }

    /// <summary>种子的生存判定，未知来源与异常种子分开处理。</summary>
    public enum SeedStatus
    {
        Normal,
        Abnormal,
        UnknownSource
    }

    [Flags]
    public enum GameteModification
    {
        None = 0,

        // 解除来源限制
        IgnoreSourceRestriction = 1 << 0,

        // 已修改基因位点
        LocusModified = 1 << 1,

        // 已跨遗传配置转换
        SchemaConverted = 1 << 2,

        // 已修改配子倍性
        PloidyModified = 1 << 3
    }
}
