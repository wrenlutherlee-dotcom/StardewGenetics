using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SpaceCore;
using StardewModdingAPI;
using StardewValley;

namespace StardewGenetics.Base;

/// <summary>
/// SpaceCore 1.28.4+ 唯一适配边界：真实技能/职业注册、图标切片、稳定字符串/整数标识校验与职业状态读取。
/// 仅在完整预检通过后调用一次静态注册；失败不重试，不写入经验或绕过 Base/Host 事务。
/// </summary>
internal sealed class GeneticsSkillRegistrar : ISkillExperienceGateway
{
    internal const string SpaceCoreModId="spacechase0.SpaceCore";
    internal const string MinimumSpaceCoreVersion="1.28.4";
    private const string SpriteSheetAsset="assets/sprites/genetics_skill.png";
    private const string BreederKey="breeder";

    private readonly GeneticsSkillRegistrationGate gate=new();
    private readonly List<Texture2D> keptTextures=new();
    private Skills.Skill? registeredSkill;
    // 多个经验事件只设置同一个标记；Base 每个更新帧至多消费一次，不在经验写入内调用配方或 UI。
    private bool recipeSyncRequested;

    /// <summary>成功经验结算后请求一次配方同步；仅消费标记，不修改经验或存档。</summary>
    internal bool TakeRecipeSyncRequest()
    {
        bool requested=recipeSyncRequested;
        recipeSyncRequested=false;
        return requested;
    }
    private GeneticsSkillRegistrationResult lastResult=new(GeneticsSkillRegistrationOutcome.NotAttempted,
        "Genetics skill registration has not been attempted.");

    internal bool Registered=>gate.State==GeneticsSkillRegistrationState.Registered&&registeredSkill!=null;
    /// <summary>已注册遗传学技能的现有 16×16 图标纹理；未注册时为 null，供经验提示复用。</summary>
    internal Texture2D? SkillIconTexture=>Registered?registeredSkill?.Icon:null;
    internal GeneticsSkillRegistrationResult LastResult=>lastResult;

    /// <summary>
    /// 进程内仅尝试一次注册。重复调用返回 AlreadyAttempted（已注册时 Registered 仍为 true 可判别），绝不重复调用 SpaceCore 注册或重试不确定失败。
    /// </summary>
    internal GeneticsSkillRegistrationResult RegisterOnce(IModHelper helper,Func<string,string> localize,
        GeneticsSkillConfig config,Func<ProgressionConfig?> getProgression)
    {
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(localize);
        if(!gate.TryBegin())
        {
            if(Registered)
                return new(GeneticsSkillRegistrationOutcome.AlreadyAttempted,
                    "Genetics skill was already registered by this Base instance; duplicate registration was skipped.",
                    lastResult.DependencyVersion,lastResult.ProfessionIds);
            return new(GeneticsSkillRegistrationOutcome.AlreadyAttempted,
                "Genetics skill registration was already attempted and failed; automatic retry is disabled.",
                lastResult.DependencyVersion,lastResult.ProfessionIds);
        }
        var result=RegisterCore(helper,localize,config,getProgression);
        gate.Complete(result.Outcome==GeneticsSkillRegistrationOutcome.Registered);
        lastResult=result;
        return result;
    }

    private GeneticsSkillRegistrationResult RegisterCore(IModHelper helper,Func<string,string> localize,
        GeneticsSkillConfig config,Func<ProgressionConfig?> getProgression)
    {
        string? dependencyVersion=null;
        IReadOnlyDictionary<string,int>? professionIds=null;
        var pendingTextures=new List<Texture2D>();
        bool registrationInvoked=false;
        try
        {
            var modInfo=helper.ModRegistry.Get(SpaceCoreModId);
            if(modInfo==null)
                return Failure(GeneticsSkillRegistrationOutcome.DependencyUnavailable,
                    $"Required dependency '{SpaceCoreModId}' is not loaded.",null);
            dependencyVersion=modInfo.Manifest.Version.ToString();
            if(modInfo.Manifest.Version.IsOlderThan(MinimumSpaceCoreVersion))
                return Failure(GeneticsSkillRegistrationOutcome.DependencyUnavailable,
                    $"Loaded SpaceCore {dependencyVersion} is older than required minimum {MinimumSpaceCoreVersion}.",
                    dependencyVersion);

            string[] existingSkills=Skills.GetSkillList()??Array.Empty<string>();
            var occupiedProfessionIds=new List<int>();
            foreach(string skillId in existingSkills)
            {
                var existing=Skills.GetSkill(skillId);
                if(existing?.Professions==null)continue;
                foreach(var profession in existing.Professions)
                {
                    if(profession!=null)occupiedProfessionIds.Add(profession.GetVanillaId());
                }
            }
            var preflight=GeneticsSkillRegistrationPlan.Preflight(config,existingSkills,GameStateQuery.Exists,
                occupiedProfessionIds,out var plan,out string preflightMessage);
            if(preflight!=GeneticsSkillRegistrationOutcome.Registered||plan==null)
                return Failure(preflight,preflightMessage,dependencyVersion);

            var sheet=helper.ModContent.Load<Texture2D>(SpriteSheetAsset);
            if(sheet==null||sheet.Width!=GeneticsSkillSpriteLayout.SheetWidth||
                sheet.Height!=GeneticsSkillSpriteLayout.SheetHeight)
            {
                return Failure(GeneticsSkillRegistrationOutcome.RegistrationFailed,
                    $"Genetics skill sprite sheet '{SpriteSheetAsset}' must be "+
                    $"{GeneticsSkillSpriteLayout.SheetWidth}x{GeneticsSkillSpriteLayout.SheetHeight}.",dependencyVersion);
            }
            var pixels=new Color[sheet.Width*sheet.Height];
            sheet.GetData(pixels);
            var skillIcon=CreateTileTexture(pixels,sheet.Width,plan.IconSpriteKey,pendingTextures);
            var pageIcon=CreatePageIconTexture(pixels,sheet.Width,plan.IconSpriteKey,pendingTextures);
            var skill=new GeneticsSpaceCoreSkill(plan.SkillId,localize,plan.NameKey,plan.DescriptionKey,getProgression)
            {
                Icon=skillIcon,
                SkillsPageIcon=pageIcon,
                ExperienceCurve=plan.ExperienceCurve.ToArray(),
                ExperienceBarColor=new Color(94,161,86)
            };
            var professionsByKey=new Dictionary<string,GeneticsSpaceCoreProfession>(StringComparer.Ordinal);
            foreach(var planned in plan.Professions)
            {
                var icon=CreateTileTexture(pixels,sheet.Width,planned.IconSpriteKey,pendingTextures);
                var profession=new GeneticsSpaceCoreProfession(skill,planned.FullId,localize,
                    planned.NameKey,planned.DescriptionKey)
                {
                    Icon=icon
                };
                if(profession.GetVanillaId()!=planned.VanillaId)
                {
                    DisposeTextures(pendingTextures);
                    return Failure(GeneticsSkillRegistrationOutcome.IdContractMismatch,
                        $"SpaceCore profession ID for '{planned.FullId}' was {profession.GetVanillaId()} "+
                        $"but the stable contract requires {planned.VanillaId}.",dependencyVersion);
                }
                professionsByKey.Add(planned.Key,profession);
                skill.Professions.Add(profession);
            }
            foreach(var pair in plan.ProfessionPairs)
            {
                if(!professionsByKey.TryGetValue(pair.FirstKey,out var first)||
                    !professionsByKey.TryGetValue(pair.SecondKey,out var second))
                {
                    DisposeTextures(pendingTextures);
                    return Failure(GeneticsSkillRegistrationOutcome.RegistrationFailed,
                        "Genetics profession branch mapping is incomplete.",dependencyVersion);
                }
                GeneticsSpaceCoreProfession? requires=null;
                if(pair.RequiresKey!=null&&!professionsByKey.TryGetValue(pair.RequiresKey,out requires))
                {
                    DisposeTextures(pendingTextures);
                    return Failure(GeneticsSkillRegistrationOutcome.RegistrationFailed,
                        $"Genetics profession parent '{pair.RequiresKey}' is missing.",dependencyVersion);
                }
                skill.ProfessionsForLevels.Add(new Skills.Skill.ProfessionPair(pair.Level,first,second,requires));
            }
            if(skill.Professions.Count!=plan.Professions.Count||
                skill.ProfessionsForLevels.Count!=plan.ProfessionPairs.Count)
            {
                DisposeTextures(pendingTextures);
                return Failure(GeneticsSkillRegistrationOutcome.RegistrationFailed,
                    "Genetics skill profession layout is incomplete before registration.",dependencyVersion);
            }

            professionIds=plan.Professions.ToDictionary(item=>item.Key,item=>item.VanillaId,StringComparer.Ordinal);
            registrationInvoked=true;
            Skills.RegisterSkill(skill);
            if(!ReferenceEquals(Skills.GetSkill(plan.SkillId),skill)||
                !GameStateQuery.Exists(plan.PlayerLevelQueryKey))
            {
                keptTextures.AddRange(pendingTextures);
                pendingTextures.Clear();
                return Failure(GeneticsSkillRegistrationOutcome.VerificationFailed,
                    "SpaceCore registration returned without exposing the expected skill and state query; partial registration may remain and no retry will be attempted.",
                    dependencyVersion,professionIds);
            }
            for(int index=0;index<plan.Professions.Count;index++)
            {
                var planned=plan.Professions[index];
                var actual=skill.Professions[index];
                if(!string.Equals(actual.Id,planned.FullId,StringComparison.Ordinal)||
                    actual.GetVanillaId()!=planned.VanillaId)
                {
                    keptTextures.AddRange(pendingTextures);
                    pendingTextures.Clear();
                    return Failure(GeneticsSkillRegistrationOutcome.VerificationFailed,
                        $"SpaceCore profession order/ID verification failed at index {index} for '{planned.FullId}'; partial registration may remain and no retry will be attempted.",
                        dependencyVersion,professionIds);
                }
            }
            keptTextures.AddRange(pendingTextures);
            pendingTextures.Clear();
            registeredSkill=skill;
            return new GeneticsSkillRegistrationResult(GeneticsSkillRegistrationOutcome.Registered,
                $"Genetics skill '{plan.SkillId}' registered with SpaceCore {dependencyVersion}; "+
                $"level curve [{string.Join(",",plan.ExperienceCurve)}]; profession IDs "+
                string.Join(", ",professionIds.Select(pair=>$"{pair.Key}={pair.Value}"))+".",dependencyVersion,
                professionIds);
        }
        catch(Exception ex)
        {
            if(!registrationInvoked)DisposeTextures(pendingTextures);
            else keptTextures.AddRange(pendingTextures);
            string detail=registrationInvoked
                ?" SpaceCore registration had already been invoked; partial registration is possible and no retry will be attempted."
                :"";
            return Failure(GeneticsSkillRegistrationOutcome.RegistrationFailed,
                $"Genetics skill registration failed: {ex.GetType().Name}: {ex.Message}.{detail}",
                dependencyVersion,professionIds);
        }
    }

    /// <summary>
    /// 读取当前本地玩家是否拥有指定遗传学职业；仅在已注册、世界就绪且职业整数 ID 属于本技能时返回 true。
    /// 异常或不完整状态一律按未激活处理（中性效果）。
    /// </summary>
    internal bool HasActiveProfession(string key)
    {
        var activeSkill=registeredSkill;
        if(!Registered||activeSkill==null||!Context.IsWorldReady||Game1.player==null)return false;
        string fullId=GeneticsSkillConfig.ProfessionFullIdFor(key);
        Skills.Skill.Profession? profession=null;
        foreach(var candidate in activeSkill.Professions)
        {
            if(candidate!=null&&string.Equals(candidate.Id,fullId,StringComparison.Ordinal))
            {
                profession=candidate;
                break;
            }
        }
        if(profession==null)return false;
        try
        {
            return Game1.player.HasCustomProfession(profession);
        }
        catch(Exception)
        {
            return false;
        }
    }

    /// <summary>读取当前本地玩家是否拥有育种家职业；供已批准的传统育种成本入口安全使用。</summary>
    internal bool HasBreederProfession()=>HasActiveProfession(BreederKey);

    bool ISkillExperienceGateway.IsAvailable=>Registered&&Context.IsWorldReady&&Game1.player!=null;

    bool ISkillExperienceGateway.HasProfession(string key)=>HasActiveProfession(key);

    /// <summary>
    /// 单次 SpaceCore 经验写入边界：仅在已注册、世界就绪、本地玩家存在且经验值为合法正数时调用一次；
    /// 不读取/比较总经验推断结果，不重试，不直接写 SpaceCore 存档，不重复发放精通或新增精通等级。
    /// 正常返回 Applied；异常/不确定返回 Uncertain 且由调用方保留已登记状态、不自动补发。
    /// </summary>
    ExperienceApplyResult ISkillExperienceGateway.TryAddExperienceOnce(int amount)
    {
        var activeSkill=registeredSkill;
        if(!Registered||activeSkill==null||!Context.IsWorldReady||Game1.player==null)
            return ExperienceApplyResult.Unavailable;
        if(amount<=0||amount>ProgressionEngine.MaximumExperiencePerSettlement)
            return ExperienceApplyResult.Rejected;
        try
        {
            string skillId=activeSkill.Id;
            if(!string.Equals(skillId,GeneticsSkillConfig.StableSkillId,StringComparison.Ordinal))
                return ExperienceApplyResult.Rejected;
            Game1.player.AddCustomSkillExperience(skillId,amount);
            recipeSyncRequested=true;
            return ExperienceApplyResult.Applied;
        }
        catch(Exception)
        {
            return ExperienceApplyResult.Uncertain;
        }
    }

    /// <summary>读取当前本地玩家由 SpaceCore 权威维护的遗传学等级与经验；未注册或异常时返回 null，不估算。</summary>
    internal SkillProgressSnapshot? ReadProgress()
    {
        var activeSkill=registeredSkill;
        if(!Registered||activeSkill==null||!Context.IsWorldReady||Game1.player==null)return null;
        try
        {
            int level=Skills.GetSkillLevel(Game1.player,activeSkill.Id);
            int experience=Skills.GetExperienceFor(Game1.player,activeSkill.Id);
            var snapshot=new SkillProgressSnapshot(level,experience,activeSkill.ExperienceCurve.Length,
                activeSkill.ExperienceCurve.ToArray());
            return snapshot.Valid()?snapshot:null;
        }
        catch(Exception)
        {
            return null;
        }
    }

    /// <summary>读取当前本地玩家实际拥有的遗传学职业键；仅用于展示实际生效/未生效效果。</summary>
    internal IReadOnlyCollection<string> GetActiveProfessionKeys()
    {
        var result=new List<string>();
        if(!Registered||!Context.IsWorldReady||Game1.player==null)
            return result.AsReadOnly();
        foreach(string key in GeneticsSkillRegistrationPlan.RequiredProfessionOrder)
        {
            if(HasActiveProfession(key))result.Add(key);
        }
        return result.AsReadOnly();
    }

    private static GeneticsSkillRegistrationResult Failure(GeneticsSkillRegistrationOutcome outcome,string message,
        string? dependencyVersion,IReadOnlyDictionary<string,int>? professionIds=null)=>
        new(outcome,message,dependencyVersion,professionIds);

    private static Texture2D CreateTileTexture(Color[] sheetPixels,int sheetWidth,string spriteKey,
        List<Texture2D> pendingTextures)
    {
        if(!GeneticsSkillSpriteLayout.TryGetTileIndex(spriteKey,out int tileIndex))
            throw new InvalidDataException($"Unknown genetics skill sprite key '{spriteKey}'.");
        Color[] pixels=ExtractTile(sheetPixels,sheetWidth,tileIndex);
        var texture=new Texture2D(Game1.graphics.GraphicsDevice,GeneticsSkillSpriteLayout.TileSize,
            GeneticsSkillSpriteLayout.TileSize,false,SurfaceFormat.Color)
        {
            Name=$"StardewGenetics.Base/genetics_skill/{spriteKey}"
        };
        texture.SetData(pixels);
        pendingTextures.Add(texture);
        return texture;
    }

    private static Texture2D CreatePageIconTexture(Color[] sheetPixels,int sheetWidth,string spriteKey,
        List<Texture2D> pendingTextures)
    {
        if(!GeneticsSkillSpriteLayout.TryGetTileIndex(spriteKey,out int tileIndex))
            throw new InvalidDataException($"Unknown genetics skill sprite key '{spriteKey}'.");
        Color[] tile=ExtractTile(sheetPixels,sheetWidth,tileIndex);
        int size=GeneticsSkillSpriteLayout.PageIconSize;
        var pixels=new Color[size*size];
        for(int y=0;y<size;y++)
        {
            for(int x=0;x<size;x++)
            {
                GeneticsSkillSpriteLayout.MapPageIconPixel(x,y,out int sourceX,out int sourceY);
                pixels[(y*size)+x]=tile[(sourceY*GeneticsSkillSpriteLayout.TileSize)+sourceX];
            }
        }
        var texture=new Texture2D(Game1.graphics.GraphicsDevice,size,size,false,SurfaceFormat.Color)
        {
            Name="StardewGenetics.Base/genetics_skill/skill_page"
        };
        texture.SetData(pixels);
        pendingTextures.Add(texture);
        return texture;
    }

    private static Color[] ExtractTile(Color[] sheetPixels,int sheetWidth,int tileIndex)
    {
        int size=GeneticsSkillSpriteLayout.TileSize;
        int sourceX=tileIndex*size;
        if(sourceX<0||sourceX+size>sheetWidth||sheetPixels.Length<sheetWidth*size)
            throw new InvalidDataException("Genetics skill sprite sheet is smaller than the required layout.");
        var tile=new Color[size*size];
        for(int y=0;y<size;y++)
            Array.Copy(sheetPixels,(y*sheetWidth)+sourceX,tile,y*size,size);
        return tile;
    }

    private static void DisposeTextures(List<Texture2D> textures)
    {
        foreach(var texture in textures)
        {
            try{texture.Dispose();}catch{}
        }
        textures.Clear();
    }

    private sealed class GeneticsSpaceCoreSkill : Skills.Skill
    {
        private readonly Func<string,string> localize;
        private readonly string nameKey;
        private readonly string descriptionKey;

        private readonly Func<ProgressionConfig?> getProgression;

        internal GeneticsSpaceCoreSkill(string id,Func<string,string> localize,string nameKey,string descriptionKey,
            Func<ProgressionConfig?> getProgression)
            : base(id)
        {
            this.getProgression=getProgression;
            this.localize=localize;
            this.nameKey=nameKey;
            this.descriptionKey=descriptionKey;
        }

        public override string GetName()=>Resolve(localize(nameKey),nameKey);

        /// <summary>为原生升级页提供短文本。职业选择及其说明由 SpaceCore 按已注册的职业对绘制。</summary>
        public override List<string> GetExtraLevelUpInfo(int level)
        {
            var lines=new List<string>();
            var progression=getProgression();
            foreach(var group in TechnologyUnlockResolver.NoticeGroups)
            {
                if(TechnologyUnlockResolver.GroupUnlockLevel(progression,group)==level)
                    lines.Add(localize("skill.genetics.levelup."+group.Key));
            }

            if(lines.Count==0)
            {
                string key=level switch
                {
                    <5=>"next-profession",
                    5 or 10=>"choose-profession",
                    _=>"next-specialization"
                };
                lines.Add(localize("skill.genetics.levelup."+key));
            }
            return lines;
        }

        public override string GetSkillPageHoverText(int level)=>
            level<=0?string.Empty:Resolve(localize(descriptionKey),descriptionKey);
    }

    private sealed class GeneticsSpaceCoreProfession : Skills.Skill.Profession
    {
        private readonly Func<string,string> localize;
        private readonly string nameKey;
        private readonly string descriptionKey;

        internal GeneticsSpaceCoreProfession(Skills.Skill skill,string id,Func<string,string> localize,
            string nameKey,string descriptionKey):base(skill,id)
        {
            this.localize=localize;
            this.nameKey=nameKey;
            this.descriptionKey=descriptionKey;
        }

        public override string GetName()=>Resolve(localize(nameKey),nameKey);

        public override string GetDescription()=>Resolve(localize(descriptionKey),descriptionKey);
    }

    private static string Resolve(string? value,string fallback)=>
        string.IsNullOrWhiteSpace(value)?fallback:value;
}
