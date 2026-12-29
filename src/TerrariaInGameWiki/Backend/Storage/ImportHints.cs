using System.Text.Json;
namespace TerrariaInGameWiki;

internal enum PasteKind { Plain, Guide, Terms, Library, Connection, Unknown }
internal static class ImportHints
{
    internal static PasteKind Detect(string s){
        s=s.Trim().TrimStart('\uFEFF');
        if(s.Length==0)return PasteKind.Unknown;
        if(s.StartsWith('<')||s.EndsWith(".html",StringComparison.OrdinalIgnoreCase))return PasteKind.Library;
        if(s.Length>64000)return PasteKind.Unknown;
        if(s.StartsWith('{')||s.StartsWith('[')){
            try{
                using var doc=JsonDocument.Parse(s,new JsonDocumentOptions{MaxDepth=24});
                if(doc.RootElement.ValueKind!=JsonValueKind.Object)return PasteKind.Unknown;
                var keys=doc.RootElement.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if(keys.Contains("items"))return PasteKind.Library;
                if(keys.Contains("entries")||keys.Contains("terms"))return PasteKind.Terms;
                if(keys.Contains("entry")||keys.Contains("gear"))return PasteKind.Guide;
                if(keys.Overlaps(["model","provider","endpoint","base_url","api_key","apiKey","vendor","baseUrl","endpointUrl"]))return PasteKind.Connection;
            }catch(JsonException){}
            return PasteKind.Unknown;
        }
        if(CommunityReader.Secret.IsMatch(s)||s.StartsWith("sk-",StringComparison.OrdinalIgnoreCase)
            ||s.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||s.StartsWith("http://",StringComparison.OrdinalIgnoreCase)
            ||s.Split('\n').Any(l=>l.Contains('=')&&new[]{"BASE_URL","API_KEY","APIKEY","MODEL=","ENDPOINT="}.Any(x=>l.Contains(x,StringComparison.OrdinalIgnoreCase))))
            return PasteKind.Connection;
        return PasteKind.Plain;
    }
    internal static string Tip(PasteKind k)=>k switch{
        PasteKind.Library=>WikiUi.T("这是整份资料。请到「配置 → 资料库」导入文件。","Use Config → Library to import the file."),
        PasteKind.Terms=>WikiUi.T("这是术语包，请在对应模组首页导入。","Import terms on the source mod page."),
        PasteKind.Connection=>WikiUi.T("疑似连接配置或密钥。请使用「配置 → AI 连接」。","Possible credentials. Use Config → AI connection."),
        PasteKind.Guide or PasteKind.Plain=>WikiUi.T("单条攻略请到物品页 → 随身手册 → 攻略分享。","For a guide open an item → Field guide → Guides."),
        _=>WikiUi.T("无法识别。请检查格式和长度。","Unrecognized format. Check syntax and length.")
    };
    internal static FieldNotePack Guide(string clip,string entry,string title,Func<string,bool> known,Func<string,string?> name){
        string text=clip.Trim().TrimStart('\uFEFF');
        var kind=Detect(text);
        if(kind is not (PasteKind.Guide or PasteKind.Plain))throw new InvalidDataException(Tip(kind));
        if(CommunityReader.Secret.IsMatch(text))throw new InvalidDataException(Tip(PasteKind.Connection));
        if(kind==PasteKind.Plain){
            if(text.Length is 0 or >1500)throw new InvalidDataException(WikiUi.T("纯文字攻略限 1 至 1500 字。","Use 1 to 1500 characters."));
            text=JsonSerializer.Serialize(new FieldNotePack(1,entry,title,text,[]));
        }
        try{
            var p=JsonSerializer.Deserialize<FieldNotePack>(text);
            if(p?.Entry!=null&&p.Entry!=entry){
                string? other=name(p.Entry);
                throw new InvalidDataException(other==null?WikiUi.T("找不到目标词条，请检查模组和版本。","Entry missing. Check installed mods and versions."):
                    WikiUi.T($"这条攻略属于「{other}」。请先打开它的攻略分享。",$"Open Guides on {other} first."));
            }
            var result=FieldNotePack.Parse(text,entry,known);
            if(string.IsNullOrWhiteSpace(result.Text)&&result.Gear.Length==0)throw new InvalidDataException(WikiUi.T("攻略为空。请添加说明或配装。","Add a tip or gear first."));
            if(CommunityReader.Secret.IsMatch(result.Text+" "+result.Title))throw new InvalidDataException(Tip(PasteKind.Connection));
            return result with {Title=title};
        }catch(JsonException){throw new InvalidDataException(Tip(PasteKind.Unknown));}
    }
}