using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
namespace TerrariaInGameWiki;

// Data-only readers. Never evaluate the page, load remote links, trust file paths in the data or import inline assets.
internal static partial class CommunityReader
{
    internal const string Example="""{"schema":1,"id":"my-guide","name":"我的攻略","version":"1.0","items":[{"id":"Terraria/Torch","title":"火把","alias":"Torch","text":"探洞时记得带上火把。"}]}""";
    internal const int MaxLibrary=128*1024*1024;
    private const int MaxFile=48*1024*1024;
    internal static readonly JsonSerializerOptions Options=new(){
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,PropertyNameCaseInsensitive=true,
        MaxDepth=24,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };
    private static InvalidDataException Bad(string zh="请检查资料包格式。",string en="Check the pack format.")=>new(WikiUi.T(zh,en));
    private static readonly Regex IdPattern=new(@"^[a-zA-Z0-9_.-]{1,100}/[a-zA-Z0-9_.-]{1,160}\z",RegexOptions.CultureInvariant);
    internal static readonly Regex Secret=new(@"(?i)\b(?:sk-[a-z\d_-]{10,}|gsk_[a-z\d_-]{10,}|AIza[a-z\d_-]{12,}|(?:api[_-]?key|access_token|authorization)[""']?\s*[:=]|bearer\s+\S+)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    internal static void Validate(CommunityPack p){
        static bool Text(string? value,int max)=>value!=null&&value.Length<=max&&
            !value.Any(x=>char.IsControl(x)&&x is not ('\n' or '\r' or '\t'));
        if(p is not {Schema:1,Items.Length:>0 and <=40000}||string.IsNullOrWhiteSpace(p.Id)||!Regex.IsMatch(p.Id,@"^[\w.-]{1,80}\z")||
            Secret.IsMatch(p.Id)||!Text(p.Version,80)||string.IsNullOrWhiteSpace(p.Version)||!Text(p.Name,100)||string.IsNullOrWhiteSpace(p.Name)||Secret.IsMatch(p.Name)||Secret.IsMatch(p.Version)||
            p.Mods?.Count>256||p.Mods?.Any(x=>!Text(x.Key,100)||!Text(x.Value,64))==true)
            throw Bad("资料包需要 schema 1、id、name、version 和 items。","Expected schema 1, id, name, version and items.");
        int slots=0;
        foreach(var e in p.Items){
            if(e?.Id==null||!IdPattern.IsMatch(e.Id)||!Text(e.Title,160)||string.IsNullOrWhiteSpace(e.Title)||
                !Text(e.Text,8000)||!Text(e.Alias,240)||e.Recipes?.Length>128)
                throw Bad("物品需填写 Mod/内部名、名称和不超过 8000 字符的说明。","Check item key (Mod/Item), title and text (up to 8000 characters).");
            if(Secret.IsMatch(e.Text)||Secret.IsMatch(e.Id)||Secret.IsMatch(e.Title)||Secret.IsMatch(e.Alias))
                throw Bad("资料疑似含有密钥。请移除后重新导入。","Possible key detected. Remove it before import.");
            foreach(var r in e.Recipes??[]){
                if(r is not {Output:>0,Materials.Length:>0 and <=256}||!Text(r.Source,120)||string.IsNullOrWhiteSpace(r.Source)||!Text(r.Station,240)||!Text(r.Conditions,500)||
                    Secret.IsMatch(r.Source)||Secret.IsMatch(r.Station)||Secret.IsMatch(r.Conditions)||
                    r.Materials.Any(x=>x?.Id==null||x.Count<=0||!IdPattern.IsMatch(x.Id)||Secret.IsMatch(x.Id))||(slots+=r.Materials.Length)>150000)throw Bad();
            }
        }
    }
    internal static T ReadSaved<T>(string path) where T:class{
        using var f=File.OpenRead(path);
        if(f.Length>MaxLibrary)throw Bad();
        return JsonSerializer.Deserialize<T>(f,Options)??throw Bad();
    }
    internal static CommunityPack ReadFile(string path,CancellationToken ct){
        var ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext is not (".json" or ".html" or ".htm")||!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||path.StartsWith("//"))
            throw Bad("请复制本机 .json 或星图 .html 文件的完整路径。","Copy a local .json or Soul Atlas .html file path.");
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(f.Length is <=0 or >MaxFile)throw Bad("请使用 48 MB 以内的非空文件。","Use a nonempty file up to 48 MB.");
        byte[] data=new byte[(int)f.Length];f.ReadExactly(data);
        ct.ThrowIfCancellationRequested();
        return Decode(data,ext!=".json",ct);
    }
    internal static CommunityPack Decode(ReadOnlySpan<byte> data,bool html,CancellationToken ct=default){
        if(data.Length>MaxFile)throw Bad();
        if(data.StartsWith(Encoding.UTF8.Preamble))data=data[Encoding.UTF8.Preamble.Length..];
        if(!html){
            var reader=new Utf8JsonReader(data,new JsonReaderOptions{MaxDepth=24});
            while(reader.Read()){
                if(reader.TokenType!=JsonTokenType.PropertyName||reader.CurrentDepth!=1)continue;
                string field=reader.GetString()!.ToLowerInvariant();
                if(field is "api_key" or "apikey" or "provider" or "endpoint" or "token")throw new InvalidDataException(ImportHints.Tip(PasteKind.Connection));
                if(field is "entry" or "gear")throw new InvalidDataException(ImportHints.Tip(PasteKind.Guide));
                if(field is "entries")throw new InvalidDataException(ImportHints.Tip(PasteKind.Terms));
            }
            return JsonSerializer.Deserialize<CommunityPack>(data,Options)??throw Bad();
        }
        return Atlas(data,ct);
    }
    // Consume exactly a JSON object, even if the single-file page has more javascript after the literal.
    private static JsonDocument Block(ReadOnlySpan<byte> data,string block,bool required=false){
        byte[] name=Encoding.ASCII.GetBytes("window.ATLAS_"+block);
        int at=data.IndexOf(name);
        if(at>=0){
            var part=data[(at+name.Length)..].TrimStart((byte)' ');
            if(part.Length>0&&part[0]=='='){
                var r=new Utf8JsonReader(part[1..],new JsonReaderOptions{MaxDepth=24});
                var doc=JsonDocument.ParseValue(ref r);
                if(doc.RootElement.ValueKind!=JsonValueKind.Object){doc.Dispose();throw Bad();}
                return doc;
            }
        }
        if(required)throw Bad("未找到完整星图。其他网页请先整理为 JSON 资料包。","Missing Soul Atlas data. Convert other pages to JSON packs first.");
        return JsonDocument.Parse("{}");
    }
    private static JsonElement At(this JsonElement v,string name)=>v.ValueKind==JsonValueKind.Object&&v.TryGetProperty(name,out var x)?x:default;
    private static IEnumerable<JsonProperty> Fields(this JsonElement v)=>v.ValueKind==JsonValueKind.Object?v.EnumerateObject():[];
    private static IEnumerable<JsonElement> Rows(this JsonElement v)=>v.ValueKind==JsonValueKind.Array?v.EnumerateArray():[];
    private static string Str(this JsonElement v,string k)=>v.At(k).ValueKind is JsonValueKind.String or JsonValueKind.Number?v.At(k).ToString().Trim():"";
    private static int Num(this JsonElement v,string k)=>v.At(k).ValueKind==JsonValueKind.Number&&v.At(k).TryGetInt32(out int n)?n:1;
    private static string First(params string[] values)=>values.FirstOrDefault(v=>v.Length!=0)??"";
    private static string Clip(string s,int n)=>s.Length<=n?s:s[..(char.IsHighSurrogate(s[n-1])?n-1:n)]+"…";
    private static CommunityPack Atlas(ReadOnlySpan<byte> raw,CancellationToken ct){
        using var all=Block(raw,"ALLITEMS",true);
        using var core=Block(raw,"DATA",true);
        using var old=Block(raw,"RECIPES17");
        using var newer=Block(raw,"REFGRAPH");
        using var drops=Block(raw,"DROPS17");
        using var wiki=Block(raw,"OBTAIN");
        using var channel=Block(raw,"CHANNELS");
        using var bosses=Block(raw,"BOSSGUIDE");
        var versions=core.RootElement.At("mods").Fields().ToDictionary(x=>x.Name,x=>x.Value.Str("version"));
        var items=new Dictionary<string,CommunityEntry>(StringComparer.Ordinal);
        foreach(var x in all.RootElement.At("items").Rows()){
            ct.ThrowIfCancellationRequested();
            string key=x.Str("k"),name=First(x.Str("zh"),x.Str("en"),key);
            var tip=First(x.Str("tip"),x.Str("tipEn"));
            if(items.Count>=40000||!items.TryAdd(key,new(key,name,Clip(tip,3000),x.Str("en"))))throw Bad();
        }
        foreach(var kv in newer.RootElement.At("nodes").Fields()){
            var n=kv.Value;
            items.TryAdd(kv.Name,new(kv.Name,First(n.Str("zh"),n.Str("en"),kv.Name),"[2.0] "+kv.Name,n.Str("en")));
        }
        var extra=new Dictionary<string,List<string>>();
        void Note(string id,string text){
            if(id==""||!items.ContainsKey(id))return;
            if(!extra.TryGetValue(id,out var lines))extra[id]=lines=[];
            if(lines.Count<20&&!lines.Contains(text))lines.Add(Clip(text,180));
        }
        void Sources(JsonElement set,string key,string tag){
            foreach(var kv in set.At("byKey").Fields()){
                foreach(var z in (key==""?kv.Value:kv.Value.At(key)).Rows()){
                    string from=First(z.Str("from"),z.Str("title"));
                    if(from==""||from.Equals("here",StringComparison.OrdinalIgnoreCase))continue;
                    Note(kv.Name,string.Join(" ",new[]{tag,z.Str("kind"),from,z.Str("qty"),z.Str("rate"),
                        string.Join(" / ",z.At("cond").Rows().Take(4).Select(v=>v.ToString()))}.Where(s=>s!="")));
                }
            }
        }
        Sources(drops.RootElement,"","[1.7]");Sources(wiki.RootElement,"methods","[Wiki]");Sources(channel.RootElement,"channels","[2.0]");
        foreach(var boss in bosses.RootElement.At("bosses").Rows()){
            if(boss.Str("spawn")!="")Note(boss.Str("spawnItem"),"[Boss] "+boss.Str("zh")+" "+boss.Str("spawn"));
        }
        foreach(var (id,lines) in extra)items[id]=items[id] with {Text=(items[id].Text+"\n"+string.Join('\n',lines)).Trim()};
        var tags=new Regex(@"\[i:([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)\]",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        foreach(var (key,entry) in items){
            if(entry.Text.Contains("[i:"))items[key]=entry with {Text=tags.Replace(entry.Text,m=>{
                var id=m.Groups[1].Value;
                return "「"+(items.GetValueOrDefault(id)?.Title??id)+"」";
            })};
        }
        var links=new Dictionary<string,List<CommunityRecipe>>();
        void Recipe(string key,JsonElement row,string tag,bool reference){
            if(!items.ContainsKey(key))return;
            var inputs=row.At(reference?"required":"ingredients").Rows().Take(257).Select(x=>
                new CommunityMaterial(x.Str(reference?"key":"id"),x.Num(reference?"stack":"count"))).ToArray();
            if(inputs.Length==0)return;
            if(!links.TryGetValue(key,out var records))links[key]=records=[];
            var station=reference?string.Join(", ",row.At("stations").Rows().Select(x=>x.ToString())):row.Str("tile");
            var notes=row.At("conditions").Rows().Select(x=>x.ToString()).Concat(row.At("groups").Rows().Select(x=>First(x.Str("label"),x.ToString())));
            records.Add(new(tag,inputs,row.Num("outputStack"),station,Clip(string.Join(" · ",notes),495)));
        }
        // Never union the three sets of edges. The two namespaces used for EternitySoul in the supplied atlas
        // are different IDs. Unresolved links are shown as-is in their source, never remapped by suffix.
        foreach(var kv in core.RootElement.At("nodes").Fields())Recipe(kv.Name,kv.Value.At("recipe"),"Atlas",false);
        foreach(var kv in old.RootElement.At("recipes").Fields())
            foreach(var r in kv.Value.Rows())Recipe(kv.Name,r,"1.7",false);
        foreach(var kv in newer.RootElement.At("recipes").Fields())
            foreach(var r in kv.Value.Rows())Recipe(kv.Name,r,"2.0",true);
        foreach(var (id,rows) in links)items[id]=items[id] with {Recipes=rows.ToArray()};
        return new(1,"soul-atlas","魂系合成星图 / Soul Atlas",First(core.RootElement.At("meta").Str("generated"),"1.7 + 2.0"),items.Values.ToArray(),versions);
    }
}
