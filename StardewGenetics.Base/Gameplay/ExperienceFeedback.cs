using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace StardewGenetics.Base;

/// <summary>
/// 仅用于经验增长 HUD 显示的临时技能图标载体；
/// 复用现有遗传学技能图标纹理，不注册为物品、不进入库存、不携带遗传身份。
/// </summary>
internal sealed class GeneticsSkillIconDisplayItem : Item
{
    private readonly Texture2D? texture;
    private readonly Rectangle sourceRect;

    internal GeneticsSkillIconDisplayItem(Texture2D? texture)
    {
        this.texture=texture;
        sourceRect=texture!=null&&texture.Width>=GeneticsSkillSpriteLayout.TileSize&&
            texture.Height>=GeneticsSkillSpriteLayout.TileSize
                ?new Rectangle(0,0,GeneticsSkillSpriteLayout.TileSize,GeneticsSkillSpriteLayout.TileSize)
                :Rectangle.Empty;
    }

    internal bool HasIcon=>texture!=null&&!texture.IsDisposed&&sourceRect.Width>0&&sourceRect.Height>0;

    public override string TypeDefinitionId=>"StardewGenetics.Base.skill_icon";
    public override string DisplayName=>string.Empty;
    public override string getDescription()=>string.Empty;
    public override bool isPlaceable()=>false;
    public override int maximumStackSize()=>1;
    protected override Item GetOneNew()=>new GeneticsSkillIconDisplayItem(texture);

    public override void drawInMenu(SpriteBatch spriteBatch,Vector2 location,float scaleSize,float transparency,
        float layerDepth,StackDrawType drawStackNumber,Color color,bool drawShadow)
    {
        if(!HasIcon)return;
        var origin=new Vector2(sourceRect.Width/2f,sourceRect.Height/2f);
        spriteBatch.Draw(texture,location+new Vector2(32f,32f),sourceRect,color*transparency,0f,origin,
            4f*scaleSize,SpriteEffects.None,layerDepth);
    }
}

/// <summary>遗传学经验增长的非阻塞原生 HUD 提示；无技能图标时回退为纯文本。</summary>
internal static class GeneticsExperienceHud
{
    internal static void ShowGain(string message,Texture2D? skillIcon)
    {
        if(string.IsNullOrWhiteSpace(message))return;
        var hud=new HUDMessage(message,3500f,fadeIn:true);
        var icon=skillIcon==null?null:new GeneticsSkillIconDisplayItem(skillIcon);
        if(icon!=null&&icon.HasIcon)hud.messageSubject=icon;
        else hud.noIcon=true;
        Game1.addHUDMessage(hud);
    }
}
