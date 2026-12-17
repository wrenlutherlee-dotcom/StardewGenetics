using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>Host 内置游戏效果契约与意图处理器；只做计划，不直接修改游戏实体。</summary>
internal static class HostEffectContracts
{
    internal const string GrowthSpeedEffectId="StardewGenetics.Host.effect.growth_speed";
    internal const string FlowerColorEffectId="StardewGenetics.Host.effect.flower_color";
    internal const double GrowthSpeedMinimum=0.5;
    internal const double GrowthSpeedMaximum=2.0;

    /// <summary>在规则冻结前注册 Host 拥有的遗传效果定义、触发契约及处理器。</summary>
    internal static bool Register(GeneticsCore core)
    {
        ArgumentNullException.ThrowIfNull(core);
        bool hasGrowthEffect=core.Phenotypes.Export().Any(effect=>effect.Id==GrowthSpeedEffectId);
        bool hasFlowerEffect=core.Phenotypes.Export().Any(effect=>effect.Id==FlowerColorEffectId);
        bool hasGrowthContract=core.Effects.Export().Any(contract=>contract.EffectId==GrowthSpeedEffectId);
        bool hasFlowerContract=core.Effects.Export().Any(contract=>contract.EffectId==FlowerColorEffectId);
        bool hasGrowthHandler=core.EffectHandlers.Contains(GrowthSpeedEffectId);
        bool hasFlowerHandler=core.EffectHandlers.Contains(FlowerColorEffectId);
        if(hasGrowthEffect||hasFlowerEffect||hasGrowthContract||hasFlowerContract||
            hasGrowthHandler||hasFlowerHandler)
        {
            if(hasGrowthEffect&&hasFlowerEffect&&hasGrowthContract&&hasFlowerContract&&
                hasGrowthHandler&&hasFlowerHandler)
                return true;
            throw new InvalidOperationException("Host effect contracts are partially registered.");
        }
        if(!core.Phenotypes.Register(new EffectDefinition(GrowthSpeedEffectId,EffectAggregation.Priority,
            GrowthSpeedMinimum,GrowthSpeedMaximum)))
            throw new InvalidOperationException("Host growth speed effect definition was rejected.");
        if(!core.Phenotypes.Register(new EffectDefinition(FlowerColorEffectId,EffectAggregation.DiscreteSet)))
            throw new InvalidOperationException("Host flower color effect definition was rejected.");
        if(!core.Effects.Register(new EffectExecutionDefinition(GrowthSpeedEffectId,EffectValueKind.Numeric,
            new[]{GrowthActionSelection.Trigger},GrowthSpeedMinimum,GrowthSpeedMaximum)))
            throw new InvalidOperationException("Host growth speed execution contract was rejected.");
        if(!core.Effects.Register(new EffectExecutionDefinition(FlowerColorEffectId,EffectValueKind.Discrete,
            new[]{FlowerColorSelection.Trigger})))
            throw new InvalidOperationException("Host flower color execution contract was rejected.");
        if(!core.EffectHandlers.Register(new GrowthSpeedHandler()))
            throw new InvalidOperationException("Host growth speed handler was rejected.");
        if(!core.EffectHandlers.Register(new FlowerColorHandler()))
            throw new InvalidOperationException("Host flower color handler was rejected.");
        return true;
    }

    private sealed class GrowthSpeedHandler:ITraitEffectHandler
    {
        public string EffectId=>GrowthSpeedEffectId;

        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)
        {
            if(context.Effect.NumericValue is not double value)
                return Array.Empty<TraitEffectIntent>();
            return new[]{new TraitEffectIntent(EffectId,GrowthActionSelection.Action,context.SubjectId,
                JsonSerializer.Serialize(value))};
        }
    }

    private sealed class FlowerColorHandler:ITraitEffectHandler
    {
        public string EffectId=>FlowerColorEffectId;

        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)
        {
            if(context.Effect.DiscreteValues.Count!=1)
                return Array.Empty<TraitEffectIntent>();
            var value=context.Effect.DiscreteValues[0];
            if(!IsValidColor(value))
                return Array.Empty<TraitEffectIntent>();
            return new[]{new TraitEffectIntent(EffectId,FlowerColorSelection.Action,context.SubjectId,
                JsonSerializer.Serialize(value))};
        }

        private static bool IsValidColor(string? value)=>
            !string.IsNullOrWhiteSpace(value)&&value.Length==7&&value[0]=='#'&&
            uint.TryParse(value.Substring(1),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out _);
    }
}
