using System.Reflection;
using HarmonyLib;
using StardewValley;
using Object=StardewValley.Object;

namespace StardewGenetics.Base;

/// <summary>
/// Base NPC 送礼偏好 Harmony 补丁：位于 Host 既有原版送礼/受管材料消耗补丁之前捕获只读评估，
/// 仅在原版 receiveGift 正常完成后提交偏好发现与 HUD；只覆盖本次礼物的喜好等级与一次额外好感度奖励，
/// 不消耗物品、不重复结算好感度、不绕过原版资格或礼物次数限制。
/// </summary>
internal static class SmapiGiftPreferenceHook
{
    private sealed class GiftScope
    {
        internal GiftScope(NPC npc,Farmer giver,Object item,int inventoryIndex,int initialStack,
            NpcGiftPreferencePlan plan,int vanillaTaste,GiftScope? previous)
        {
            Npc=npc;
            Giver=giver;
            Item=item;
            InventoryIndex=inventoryIndex;
            InitialStack=initialStack;
            Plan=plan;
            VanillaTaste=vanillaTaste;
            Previous=previous;
        }

        internal NPC Npc {get;}
        internal Farmer Giver {get;}
        internal Object Item {get;}
        internal int InventoryIndex {get;}
        internal int InitialStack {get;}
        internal NpcGiftPreferencePlan Plan {get;}
        internal int VanillaTaste {get;}
        internal GiftScope? Previous {get;}
        internal bool TasteOverridden;
        internal bool Compatible=true;
        internal bool BonusPending;
        internal bool Completed;
    }

    private static NpcPreferenceRuntime? runtime;
    private static Action<string>? log;
    [ThreadStatic] private static GiftScope? currentGift;
    [ThreadStatic] private static bool evaluatingVanillaTaste;

    internal static bool Install(string modId,NpcPreferenceRuntime giftRuntime,Action<string>? warn)
    {
        runtime=giftRuntime??throw new ArgumentNullException(nameof(giftRuntime));
        log=warn;
        var harmony=new Harmony(modId);
        var patched=new List<MethodInfo>();
        try
        {
            var receive=AccessTools.Method(typeof(NPC),nameof(NPC.receiveGift),
                new[]{typeof(Object),typeof(Farmer),typeof(bool),typeof(float),typeof(bool)});
            var taste=AccessTools.Method(typeof(NPC),nameof(NPC.getGiftTasteForThisItem),
                new[]{typeof(Item)});
            var friendship=AccessTools.Method(typeof(Farmer),nameof(Farmer.changeFriendship),
                new[]{typeof(int),typeof(NPC)});
            if(!IsDeclaredPatchable(receive,typeof(NPC))||!IsDeclaredPatchable(taste,typeof(NPC))||
                !IsDeclaredPatchable(friendship,typeof(Farmer)))
            {
                warn?.Invoke("Base NPC gift preference hook targets are unavailable; gift preferences fall back to vanilla behavior.");
                return false;
            }
            patched.Add(receive!);
            harmony.Patch(receive!,prefix:new HarmonyMethod(Require(nameof(ReceiveGiftPrefix)))
            {
                priority=Priority.High
            },postfix:new HarmonyMethod(Require(nameof(ReceiveGiftPostfix))),
                finalizer:new HarmonyMethod(Require(nameof(ReceiveGiftFinalizer))));
            patched.Add(taste!);
            harmony.Patch(taste!,postfix:new HarmonyMethod(Require(nameof(GetGiftTastePostfix)))
            {
                priority=Priority.Last
            });
            patched.Add(friendship!);
            harmony.Patch(friendship!,prefix:new HarmonyMethod(Require(nameof(ChangeFriendshipPrefix)))
            {
                priority=Priority.First
            });
            return true;
        }
        catch(Exception ex)
        {
            UnpatchInstalled(harmony,modId,patched);
            warn?.Invoke($"Base NPC gift preference hook installation failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static bool IsDeclaredPatchable(MethodInfo? method,Type declaringType)
        =>method!=null&&method.DeclaringType==declaringType&&
          !method.IsAbstract&&!method.ContainsGenericParameters;

    private static void UnpatchInstalled(Harmony harmony,string modId,IEnumerable<MethodInfo> patched)
    {
        foreach(var method in patched.Distinct())
        {
            try{harmony.Unpatch(method,HarmonyPatchType.All,modId);}
            catch{}
        }
    }

    private static MethodInfo Require(string name)=>
        typeof(SmapiGiftPreferenceHook).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)
        ??throw new MissingMethodException(nameof(SmapiGiftPreferenceHook),name);

    private static void ReceiveGiftPrefix(NPC __instance,Object o,Farmer giver,out GiftScope? __state)
    {
        __state=null;
        var current=runtime;
        if(current==null||__instance==null||o==null||giver==null)return;
        try
        {
            if(currentGift!=null&&ReferenceEquals(currentGift.Npc,__instance))return;
            // Host only consumes gifts from the giver's active backpack slot; capture that
            // exact source so the postfix can verify real consumption before committing.
            int inventoryIndex=giver.CurrentToolIndex;
            if(inventoryIndex<0||inventoryIndex>=giver.Items.Count||
                !ReferenceEquals(giver.Items[inventoryIndex],o)||o.Stack<=0)return;
            int initialStack=o.Stack;
            int vanillaTaste;
            bool previous=evaluatingVanillaTaste;
            evaluatingVanillaTaste=true;
            try{vanillaTaste=__instance.getGiftTasteForThisItem(o);}
            finally{evaluatingVanillaTaste=previous;}
            if(!NpcPreferenceEngine.IsStandardTaste(vanillaTaste))return;
            var plan=current.TryPrepareGift(__instance,giver,o,vanillaTaste);
            if(plan==null||!NpcPreferenceEngine.IsStandardTaste(plan.Evaluation.FinalTaste))return;
            var scope=new GiftScope(__instance,giver,o,inventoryIndex,initialStack,plan,vanillaTaste,currentGift);
            currentGift=scope;
            __state=scope;
        }
        catch(Exception ex)
        {
            log?.Invoke($"Base NPC gift preference capture failed safely: {ex.GetType().Name}");
        }
    }

    private static void GetGiftTastePostfix(NPC __instance,ref int __result)
    {
        if(evaluatingVanillaTaste)return;
        var scope=currentGift;
        if(scope==null||!scope.Compatible||!ReferenceEquals(scope.Npc,__instance))return;
        if(__result!=scope.VanillaTaste)
        {
            scope.Compatible=false;
            return;
        }
        __result=scope.Plan.Evaluation.FinalTaste;
        scope.TasteOverridden=true;
        if(scope.Plan.Evaluation.BonusEligible)scope.BonusPending=true;
    }

    private static void ChangeFriendshipPrefix(Farmer __instance,ref int amount,NPC n)
    {
        var scope=currentGift;
        if(scope==null||!scope.Compatible||!scope.BonusPending||
            !ReferenceEquals(scope.Giver,__instance)||!ReferenceEquals(scope.Npc,n))return;
        scope.BonusPending=false;
        if(amount<=0||scope.Plan.Evaluation.BonusPercent<=0)return;
        int extra=(int)(amount*(scope.Plan.Evaluation.BonusPercent/100f));
        if(extra>0)amount+=extra;
    }

    private static bool Consumed(GiftScope scope)
    {
        var giver=scope.Giver;
        if(scope.InventoryIndex<0||scope.InventoryIndex>=giver.Items.Count)return false;
        var current=giver.Items[scope.InventoryIndex];
        if(scope.InitialStack<=1)
            return current==null;
        return current!=null&&ReferenceEquals(current,scope.Item)&&
            scope.Item.Stack==scope.InitialStack-1;
    }

    private static void ReceiveGiftPostfix(GiftScope? __state)
    {
        if(__state==null||!__state.Compatible||__state.Completed)return;
        __state.Completed=true;
        // receiveGift can return normally when Host/another prefix skipped the original
        // body. Only commit after the taste override ran and the exact source stack
        // shows the single Host consumption; rollback/skip/rejection records nothing.
        if(!__state.TasteOverridden||!Consumed(__state))
        {
            __state.Compatible=false;
            return;
        }
        try{runtime?.CommitGift(__state.Plan);}
        catch(Exception ex){log?.Invoke($"Base NPC gift preference commit failed safely: {ex.GetType().Name}");}
    }

    private static Exception? ReceiveGiftFinalizer(Exception? __exception,GiftScope? __state)
    {
        if(__state==null)return __exception;
        if(ReferenceEquals(currentGift,__state))currentGift=__state.Previous;
        else
        {
            var cursor=currentGift;
            while(cursor!=null&&!ReferenceEquals(cursor,__state))cursor=cursor.Previous;
            if(cursor!=null)currentGift=__state.Previous;
        }
        if(__exception!=null)__state.Compatible=false;
        return __exception;
    }
}
