using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;


namespace TerrariaInGameWiki;

internal enum ModNameMode { Bilingual, Chinese, Original }
internal sealed record Term(string Name, string[] Aliases, Dictionary<string,string>? Text = null, bool IncludesSuggestions = false);
internal sealed record ModPack(int Schema, string Mod, Dictionary<string,Term> Entries);
internal sealed record FieldNames(string Original, string Chinese, string Origin, string[] RawTips, string[] ExtraNames);
internal sealed record MachineTerms(string Hash, Dictionary<string,string> Words);
internal sealed record LexiconData
{
    public ModNameMode Mode {get;init;}
    public Dictionary<string,Term> Personal {get;init;}=new();
    public Dictionary<string,Term> Shared {get;init;}=new();
    public Dictionary<string,MachineTerms> Machine {get;init;}=new();
}

// Keys are typed wiki IDs (item:Mod/InternalName, buff:Mod/InternalName etc.), never load-order slots.
internal sealed class ModLexicon
{
    private readonly string file;
    private static readonly JsonSerializerOptions Json=new() {
        MaxDepth=10,PropertyNameCaseInsensitive=true,WriteIndented=true,
        Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow };
    private static readonly Dictionary<string,string[]> Nicknames=new(){
        ["npc:4"]=["克眼"],["npc:113"]=["肉山"],["npc:398"]=["月总","月球领主"],
        ["npc:107"]=["哥布林工匠","重铸商"],["item:4956"]=["天顶","Zenith"]
    };
    private volatile LexiconData data=new();
    // Background imports have their own per-language cache. Never put a French
    // translation in the shared Chinese dictionary, or export it with a term pack.
    internal AutoModFields Automatic {get;set;}=AutoModFields.Empty;
    internal ModLexicon Snapshot(AutoModFields fields)
    {
        var copy=(ModLexicon)MemberwiseClone();
        copy.Automatic=fields;
        return copy;
    }
    internal readonly Dictionary<string,WikiEntry> Raw;
    private readonly Dictionary<int,WikiEntry> placers=new();
    internal ModNameMode Mode=>data.Mode;
    internal string? Warning {get;private set;}
    internal ModLexicon(string directory,IEnumerable<WikiEntry> source)
    {
        Raw=source.ToDictionary(x=>x.Id,StringComparer.OrdinalIgnoreCase);
        foreach(var entry in Raw.Values)
            if(entry.RuntimeData?.Item is {} item && entry.RuntimeData.Tile==null)placers.TryAdd(item.ItemId,entry);
        file=Path.Combine(directory,"ModTerms.json");
        if(!File.Exists(file))return;
        try {
            var saved=JsonSerializer.Deserialize<LexiconData>(File.ReadAllText(file),Json);
            if(saved==null||saved.Machine==null||saved.Personal==null||saved.Shared==null||!Enum.IsDefined(saved.Mode))throw new InvalidDataException();
            foreach(var row in saved.Personal.Values.Concat(saved.Shared.Values))Validate(row);
            foreach(var row in saved.Machine.Values)
                if(row?.Words==null||row.Words.Any(k=>k.Value==null))throw new InvalidDataException();
            data=saved;
        } catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException or InvalidDataException or ArgumentException){
            Warning=WikiL10n.T("术语文件读取失败，已保留原文件。请检查 ModTerms.json。","Check ModTerms.json. The unreadable file has been preserved.");
        }
    }
    private void Commit(LexiconData next)
    {
        if(Warning!=null)throw new InvalidDataException(Warning);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,JsonSerializer.Serialize(next,Json),new UTF8Encoding(false));
            File.Move(temp,file,true);
            data=next;
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
    internal void SetMode(ModNameMode mode)=>Commit(data with {Mode=mode});
    internal Term? Personal(string id)=>data.Personal.GetValueOrDefault(id);
    internal Term? Shared(string id)=>data.Shared.GetValueOrDefault(id);
    internal static bool Han(string s)=>s.Any(c=>c is >= '\u3400' and <= '\u9fff');
    private static bool Clean(string? s,int max)=>s!=null && s.Length<=max && s.All(c=>!char.IsControl(c) && c!='[' && c!=']' && c!='\u202e');
    private static void Validate(Term? row)
    {
        if(row==null||!Clean(row.Name,80)||row.Aliases==null||row.Aliases.Length>20||
            row.Aliases.Any(a=>!Clean(a,80)||string.IsNullOrWhiteSpace(a))||
            row.Text is {Count:>96}||row.Text?.Any(p=>!Clean(p.Key,768)||!Clean(p.Value,768)||string.IsNullOrWhiteSpace(p.Value))==true)
            throw new InvalidDataException(WikiL10n.T("无效术语。名称限 80 字，别名最多 20 个，不接受控制符或方括号。","Invalid term. Max 80 characters, 20 aliases, no controls or brackets."));
    }
    internal void Edit(string id,string name,string aliases)
    {
        var row=new Term(name.Trim(),aliases.Split([',','，','、',';','；','|'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        Validate(row);
        var map=new Dictionary<string,Term>(data.Personal);
        if(row.Name.Length==0&&row.Aliases.Length==0)map.Remove(id);
        else map[Raw[id].Id]=row;
        Commit(data with {Personal=map});
    }
    internal string Export(string mod,bool includeMachine=false)
    {
        var entries=new Dictionary<string,Term>();
        foreach(var e in Raw.Values.Where(e=>e.SourceMod==mod)){
            var p=Personal(e.Id);var s=Shared(e.Id);var m=includeMachine?Translations(e):null;
            if(!includeMachine && s?.IncludesSuggestions==true)s=null;
            var name=First(p?.Name,s?.Name,m?.GetValueOrDefault(e.Title));
            var aliases=Merge(p,s);
            var texts=new Dictionary<string,string>(s?.Text??[]);
            if(m!=null)foreach(var (k,v) in m)if(k!=e.Title && Clean(k,768)&&Clean(v,768))texts.TryAdd(k,v);
            if(name.Length>0||aliases.Length>0||texts.Count>0){
                var t=new Term(name,aliases.Take(20).ToArray(),texts.Count>0?texts:null,m!=null||s?.IncludesSuggestions==true);
                Validate(t);entries.Add(e.Id,t);
            }
        }
        if(entries.Count==0)throw new InvalidDataException(WikiL10n.T("暂无可分享内容，请先添加译名、别名或完成翻译。","Save a term or translate an entry first."));
        return JsonSerializer.Serialize(new ModPack(1,mod,entries),Json);
    }
    internal ModPack Preview(string json,string mod)
    {
        if(json.Length>4_000_000)throw new InvalidDataException("Term pack > 4 MB");
        var pack=JsonSerializer.Deserialize<ModPack>(json,Json);
        if(pack?.Schema!=1||pack.Mod!=mod||pack.Entries==null||pack.Entries.Count is <1 or >20000)
            throw new InvalidDataException(WikiL10n.T("版本、来源模组或数量不符。","Wrong pack version, source or size."));
        foreach(var (id,row) in pack.Entries){
            if(!Raw.TryGetValue(id,out var entry)||entry.SourceMod!=mod||entry.Id!=id)
                throw new InvalidDataException(WikiL10n.T("包含本模组不存在的 ID，请核对版本。","Unknown ID for this mod. Check versions."));
            Validate(row);
            if(row.Text!=null && (row.Text.Keys.Except(ModText.Fields(entry)).Any() || row.Text.Any(p=>!ModText.PreservesValues(p.Key,p.Value))))
                throw new InvalidDataException(WikiL10n.T("说明原文、数值或标记与此版本不符。","Original text differs from this version."));
        }
        return pack;
    }
    internal void Import(ModPack pack)
    {
        var map=new Dictionary<string,Term>(data.Shared);
        foreach(var (key,row) in pack.Entries)map[key]=row;
        Commit(data with {Shared=map});
    }
    internal void ClearShared(string mod)=>Commit(data with {Shared=data.Shared.Where(p=>!Raw.TryGetValue(p.Key,out var e)||e.SourceMod!=mod).ToDictionary()});
    internal void Cache(IReadOnlyDictionary<string,MachineTerms> batch)
    {
        var map=new Dictionary<string,MachineTerms>(data.Machine);
        foreach(var (id,t) in batch){
            var words=new Dictionary<string,string>(Translations(Raw[id])??[]);
            foreach(var (k,v) in t.Words)words[k]=v;
            map[id]=t with {Words=words};
        }
        Commit(data with {Machine=map});
    }
    internal bool HasTranslation(WikiEntry entry)=>Translations(entry)?.Keys.Any(k=>k!=entry.Title)==true ||
        Automatic.Entries.ContainsKey(entry.Id);
    private Dictionary<string,string>? Translations(WikiEntry entry)=>
        data.Machine.TryGetValue(entry.Id,out var m)&&m.Hash==ModText.Hash(entry)?m.Words:null;
    private static string First(params string?[] values)=>values.FirstOrDefault(v=>!string.IsNullOrWhiteSpace(v))??"";
    private static string[] Merge(Term? a,Term? b)=>(a?.Aliases??[]).Concat(b?.Aliases??[]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    internal string[] Missing(WikiEntry e)
    {
        var s=Shared(e.Id);var p=Personal(e.Id);var m=Translations(e);
        var automatic=Automatic.Language=="zh-Hans"?Automatic.Entries.GetValueOrDefault(e.Id):null;
        bool local=WikiL10n.IsChinese && Mode!=ModNameMode.Original && OfflineModGuide.Supports(e.SourceMod);
        return ModText.Fields(e).Where(f=>ModText.Foreign(f)&&
            !(f==e.Title && First(p?.Name,s?.Name,e.Aliases.FirstOrDefault(Han),local?OfflineModGuide.Name(e):null).Length>0) &&
            !(local && f!=e.Title && OfflineModGuide.Field(e.SourceMod,f)!=null) &&
            s?.Text?.ContainsKey(f)!=true && m?.ContainsKey(f)!=true && automatic?.ContainsKey(f)!=true).ToArray();
    }
    internal WikiEntry Apply(WikiEntry e)
    {
        // Map labels may be missing in this language. Use only a real placing item;
        // multiple styles must not rename a whole tile family after the first variant.
        if(e.SourceMod!="Terraria" && e.RuntimeData?.Tile is {PlacedBy:[var id]} tile &&
            e.Title.EndsWith(" #"+tile.TileId,StringComparison.Ordinal) && placers.TryGetValue(id,out var place) &&
            place.SourceMod==e.SourceMod)
        {
            var label=Apply(place).Title;
            if(!string.IsNullOrWhiteSpace(label) && !LocalizedLabels.LooksLikeKey(label))
                e=e with {Title=label,Aliases=[..e.Aliases,e.Title]};
        }
        var p=Personal(e.Id);var s=Shared(e.Id);
        var m=Translations(e);
        var auto=Automatic.Entries.GetValueOrDefault(e.Id);
        bool localized=auto!=null && Automatic.Language!="zh-Hans";
        var key=e.SourceMod=="Terraria" && e.PrimaryIcon is {VanillaId:int vanilla} icon &&
            e.Kind is WikiEntryKind.Item or WikiEntryKind.Boss or WikiEntryKind.Npc
            ?icon.Kind.ToString().ToLowerInvariant()+":"+vanilla:e.Id;
        var defaults=Nicknames.GetValueOrDefault(key)??[];
        bool show=(WikiL10n.IsChinese || auto!=null) && Mode!=ModNameMode.Original;
        bool local=show && !localized && OfflineModGuide.Supports(e.SourceMod);
        var guide=local?OfflineModGuide.Find(e):null;
        string name=local?guide?.Name??OfflineModGuide.Name(e):"";
        bool localFields=local && e.RuntimeData?.Item is {} item &&
            (OfflineModGuide.Field(e.SourceMod,item.DamageType)!=null || item.Tooltip.Any(t=>OfflineModGuide.Field(e.SourceMod,t)!=null));
        if(p==null&&s==null&&m==null&&auto==null&&defaults.Length==0&&name.Length==0&&!localFields)return e;
        var native=Han(e.Title)?e.Title:"";
        string translatedName=auto?.GetValueOrDefault(e.Title)??"";
        string machine=First(m?.GetValueOrDefault(e.Title),localized?null:translatedName);
        string wiki=e.Aliases.FirstOrDefault(Han)??"";
        string cn=First(p?.Name,native,s?.IncludesSuggestions==true?null:s?.Name,wiki,name,s?.Name,machine);
        string origin=cn==""?"":cn==p?.Name?"个人修正":cn==native?"游戏译名":cn==s?.Name&&s.IncludesSuggestions==false?"社区术语":
            cn==wiki?"百科":cn==name?"内置中文":cn==s?.Name?"社区包 · 含 AI 草稿":"AI 参考译名";
        var aliases=e.Aliases.Concat(Merge(p,s)).Concat(defaults).Concat(guide?.Aliases??[]).Concat([e.Title,cn,name,s?.Name??"",machine,translatedName])
            .Where(a=>a.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string title=!show?e.Title:localized?First(p?.Name,translatedName,e.Title):First(cn,e.Title);
        aliases.RemoveAll(a=>a==title);
        string Local(string text){
            if(!show)return text;
            string translated=localized?auto!.GetValueOrDefault(text)??"":
                First(s?.Text?.GetValueOrDefault(text),local?OfflineModGuide.Field(e.SourceMod,text):null,
                    m?.GetValueOrDefault(text),auto?.GetValueOrDefault(text));
            return translated.Length==0?text:Mode==ModNameMode.Bilingual?translated+"  /  "+text:translated;
        }
        var data=e.RuntimeData;
        List<WikiRecipe> Recipes(List<WikiRecipe> list)=>list.Select(r=>r with {Conditions=r.Conditions.Select(Local).ToList()}).ToList();
        // Name-only and built-in notes never need to copy the potentially large recipe graph.
        if(m==null && s?.Text==null && auto==null){
            if(localFields && data?.Item is {} it)
                data=data with {Item=it with {Tooltip=it.Tooltip.Select(Local).ToList(),DamageType=Local(it.DamageType)}};
            if(data?.Buff is {} named)data=data with {Buff=named with {Name=title}};
        }
        else {
        if(data?.Item is {} i)data=data with {Item=i with {Tooltip=show?ModText.TooltipSegments(i.Tooltip).Select(Local).ToList():i.Tooltip,DamageType=Local(i.DamageType),
            CraftedFrom=Recipes(i.CraftedFrom),UsedIn=Recipes(i.UsedIn),
            SoldBy=i.SoldBy.Select(x=>x with {Conditions=x.Conditions.Select(Local).ToList()}).ToList(),
            DroppedBy=i.DroppedBy.Select(x=>x with {Conditions=x.Conditions.Select(Local).ToList()}).ToList(),
            OpenedFrom=i.OpenedFrom.Select(x=>x with {Conditions=x.Conditions.Select(Local).ToList()}).ToList(),
            ContainsLoot=i.ContainsLoot.Select(x=>x with {Conditions=x.Conditions.Select(Local).ToList()}).ToList()}};
        if(data?.Npc is {} npc)data=data with {Npc=npc with {
            Sells=npc.Sells.Select(x=>x with {Conditions=x.Conditions.Select(Local).ToList()}).ToList(),
            Drops=npc.Drops.Select(x=>x with {Conditions=x.Conditions.Select(Local).ToList()}).ToList()}};
        if(data?.Buff is {} buff)data=data with {Buff=buff with {Name=title,Description=Local(buff.Description)}};
        }
        var extra=aliases.Append(title).Except(e.Aliases.Append(e.Title).Append(e.EnglishTitle),StringComparer.OrdinalIgnoreCase).ToArray();
        return e with {Title=title,Aliases=aliases,RuntimeData=data,Names=new(e.Title,cn,origin,e.RuntimeData?.Item?.Tooltip.ToArray()??[],extra)};
    }
}
