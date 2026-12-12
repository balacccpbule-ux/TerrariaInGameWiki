using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

public sealed record AiRecipeMaterial(string Name,int Needed,int Credited,string[] Alternatives);
public sealed record AiStepMaterial(string Name,int Needed,int Personal,int Storage,int Planned)
{
    public string? EntryId {get;init;}
    public string[] Alternatives {get;init;}=[];
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ObservedChestStock {get;init;}
    public int Credited=>Personal+Storage;
    public int Missing=>Math.Max(0,Needed-Credited-Planned);
}
public sealed record AiRecipeStep(int Index,int Parent,string ProductId,string Key,string Name,int Crafts,
    int Output,string[] Stations,string[] Conditions,AiStepMaterial[] Materials);
public sealed record AiVerifiedRecipe(string ProductId,string Key,string Name,string Owner,int Yield,
    AiRecipeMaterial[] Materials,string[] Stations,string[] Conditions,bool Partial)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public AiRecipeStep[]? Steps {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? TreeSignature {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool TreeIncomplete {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? SyncedChestCount {get;init;}
    internal ChestCoverage Scope=>!Partial?ChestCoverage.Complete:SyncedChestCount>0?ChestCoverage.OpenOnly:ChestCoverage.Unobserved;
    internal string RouteText()
    {
        if(Steps is not {Length:>0})return "";
        var lines=new List<string>{Partial?
            $"按本人的背包、随身仓和已同步工作区箱子推算。{KnownMaterialCounts.Label(Scope)}，队友物品不计入；未查看的箱子也可能已有中间成品。":
            "按同一份库存分配（个人含随身仓，箱子为工作区箱存）。下级材料用于补上级缺口。"};
        foreach(var group in Steps.SelectMany(s=>s.Materials).GroupBy(m=>m.EntryId??m.Name).Where(g=>g.Count()>1))
        {
            long needed=group.Sum(m=>(long)m.Needed),used=group.Sum(m=>(long)m.Credited),missing=group.Sum(m=>(long)m.Missing);
            lines.Add($"{group.First().Name}跨步骤共需{needed}，已核实分配{used}，"+
                (Partial && missing>0?$"最多还有{missing}待核实。":$"还缺{missing}。"));
        }
        foreach(var step in Steps)
        {
            string place=step.Stations.Length==0?"徒手":string.Join("、",step.Stations);
            string ingredients=string.Join("；",step.Materials.Select(m=>$"{m.Name}"+(m.Alternatives.Length==0?"":"（含可替代材料）")+$"需{m.Needed}（个人{m.Personal}、"+
                (Scope==ChestCoverage.Unobserved?"箱存未知":Scope==ChestCoverage.OpenOnly?(m.ObservedChestStock is int actual?$"当前箱实有{actual}、本步分配{m.Storage}，其他箱存未知":$"当前箱分配{m.Storage}，其他箱存未知"):$"箱子{m.Storage}")+
                (m.Planned>0?$"、前序余量{m.Planned}":"")+(m.Missing>0?(Partial?$"，尚有{m.Missing}待核实":$"，还缺{m.Missing}"):"，已齐")+"）"));
            lines.Add($"{step.Name} ×{step.Output} · {place}：{ingredients}。"+
                (step.Conditions.Length>0?"条件："+string.Join("、",step.Conditions)+"。":""));
        }
        if(TreeIncomplete)lines.Add("有步骤受当前可见范围或展开上限影响，未展开部分需另行核对。");
        return string.Join("\n",lines);
    }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? RequestedOutput {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? PlanTarget {get;init;}
    internal int GoalCount=>PlanTarget??RequestedOutput??1;
    public bool Ready=>Materials.All(m=>m.Credited>=m.Needed);
    internal string Summary()
    {
        var missing=Materials.Where(m=>m.Credited<m.Needed).Select(m=>$"{m.Name}×{m.Needed-m.Credited}");
        return Ready?$"{Name}的这条配方材料已齐。":Partial?
            $"{Name}尚未确认材料齐备，{KnownMaterialCounts.Label(Scope)}。按已核实库存待补：{string.Join("、",missing)}。":
            $"{Name}按已核实库存还缺{string.Join("、",missing)}。";
    }
    internal string Instructions()
    {
        var costs=Materials.Select(m=>$"{m.Name}×{m.Needed}"+(m.Alternatives.Length>0?$"（可替代：{string.Join("、",m.Alternatives)}）":""));
        string place=Stations.Length==0?"徒手":"在"+string.Join("、",Stations);
        return (RequestedOutput is int n?$"目标 {Name}×{n}。":"")+$"{(Owner=="Terraria"?"原版":Owner)}配方：{place}用{string.Join("、",costs)}制作{Name}×{Yield}。"+
            (Conditions.Length>0?"还需满足："+string.Join("、",Conditions)+"。":"")+(Partial?"未同步的仓储数量未知。":"");
    }
}

internal static class AiShortAnswer
{
    internal static string? Preview(string text,string? question)
    {
        if(string.IsNullOrWhiteSpace(question) || Regex.IsMatch(question,"详细|展开|完整攻略|逐步|长篇|深入"))return null;
        int limit=Regex.IsMatch(question,"三[句行]|3[句行]")?3:Regex.IsMatch(question,"两[句行]|二[句行]|2[句行]")?2:
            Regex.IsMatch(question,"一[句行]|1[句行]|简短|简答|只说|直接(回答|告诉)|只要结论")?1:
            question.Length<=45 && Regex.IsMatch(question,"谁|哪里|哪儿|哪买|在哪|哪.{0,4}买|多少|能不能|可以吗|能.*吗|够吗|有吗|缺什么|怎么做|怎么合成")?2:0;
        if(limit==0)return null;
        var sentences=Regex.Matches(text,@"[^。！？!?\r\n]+[。！？!?]*").Select(m=>m.Value.Trim())
            .Select(s=>Regex.Replace(s,@"^【[^】]{1,24}】\s*",""))
            .Where(s=>s.Length>0 && !(s.StartsWith('*') && s.EndsWith('*') && !s.StartsWith("**"))).ToList();
        if(sentences.Count==0)return null;
        // Keep the direct answer ahead of an opening greeting, including in older sessions.
        var selected=sentences.Where(s=>!Regex.IsMatch(s,@"^(?:好[的呀]|好[哦哒]|收到|当然可以|回来啦|没问题)(?:喵|呀|啦|哦)?[~～。！!：:]*$"))
            .Take(limit).ToArray();
        if(selected.Length==0)return null;
        var preview=string.Join("\n",selected);
        return preview==text.Trim() || sentences.Count<=limit && text.Trim().Length<=preview.Length+2?null:preview;
    }
}
