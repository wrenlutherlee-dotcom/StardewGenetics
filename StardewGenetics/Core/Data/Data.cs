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

    public enum GameteType
    {
        Normal,         // 普通配子
        Universal     // 万能配子
    }

    [Flags]
    public enum GameteModification
    {
        None = 0,

        // 解除来源限制
        IgnoreSourceRestriction = 1 << 0,

        // 允许修改基因位点
        AllowLocusModification = 1 << 1,

        // 允许跨遗传配置转换
        AllowSchemaConversion = 1 << 2,

        // 允许修改配子倍性
        AllowPloidyModification = 1 << 3
    }
}
