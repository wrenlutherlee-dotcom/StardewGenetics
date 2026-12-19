namespace StardewGenetics.Base;

/// <summary>
/// 遗传材料详情内的品种登记面板：仅对合法检视材料提供主动登记入口，
/// 初始状态遵循可见性（受限/未掌握/名称），显式登记反馈由统一操作结果映射。
/// </summary>
internal sealed class VarietyMaterialPanel
{
    private readonly GeneticsBrowserText text;
    private readonly Func<string,VarietyMutationResult> register;
    private readonly bool canShowMatchedName;

    internal VarietyMaterialPanel(GeneticsBrowserText text,Func<string,VarietyMutationResult> register,
        MaterialVarietyPresentation? initial)
    {
        this.text=text??throw new ArgumentNullException(nameof(text));
        this.register=register??throw new ArgumentNullException(nameof(register));
        StatusText=VarietyPresentation.MaterialStatusText(initial,text);
        canShowMatchedName=initial!=null&&initial.Allowed&&initial.GenotypeKnown;
    }

    internal string Header=>text.Text("variety.material.header");
    internal string FieldLabel=>text.Text("variety.field.name");
    internal string RegisterLabel=>text.Text("variety.action.register");
    internal string NameInput {get;set;}="";
    internal string StatusText {get;private set;}
    internal string Feedback {get;private set;}="";

    internal void Register()
    {
        VarietyMutationResult result;
        try{result=register(NameInput);}
        catch(Exception){result=new(VarietyMutationStatus.Unavailable);}
        Feedback=VarietyFeedbackFormatter.Describe(result,text);
        if(result.Record!=null&&(result.Status==VarietyMutationStatus.Registered||
            result.Status==VarietyMutationStatus.Duplicate))
        {
            if(canShowMatchedName)StatusText=text.Format("variety.status.matched",result.Record.Name);
            if(result.Status==VarietyMutationStatus.Registered)NameInput=string.Empty;
        }
    }

}
