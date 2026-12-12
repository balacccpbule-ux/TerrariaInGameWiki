using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

public static class MediaWikiHtml
{
    private sealed record Node(string Tag)
    {
        public string Text = "";
        public string Href = "";
        public string Class = "";
        public bool Hidden;
        public readonly List<Node> Children = [];
        public string Content() => Hidden ? "" : Tag == "#text" ? Text : string.Concat(Children.Select(n=>n.Content()));
    }

    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(2);
    private static Regex Pattern(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Deadline);
    private static readonly Regex Tokens = Pattern("""<!--[\s\S]*?-->|</?[\w:-]+(?:[^>"']|"[^"]*"|'[^']*')*>|[^<]+|<""");
    private static readonly Regex TagName = Pattern(@"^</?([\w:-]+)");
    private static readonly Regex Attr = Pattern("""\s([\w:-]+)\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>]+))""");
    private static readonly Regex Spaces = Pattern(@"\s+");
    private static readonly HashSet<string> Void = new("area base br col embed hr img input link meta param source track wbr".Split());
    private static readonly HashSet<string> Remove = new("script style sup noscript iframe figure nav audio video".Split());
    private static readonly HashSet<string> Noise = new("navbox vertical-navbox mw-editsection hatnote toc noprint reference references metadata nomobile printfooter catlinks thumb mw-indicators".Split());
    private static readonly HashSet<string> OmitHeadings = new(StringComparer.OrdinalIgnoreCase) {
        "历史","版本历史","更新历史","参考","参考资料","外部链接","导航","图库","History","References","External links","Navigation","Gallery" };
    private static string Clean(string s) => Spaces.Replace(s," ").Trim();

    private static Node Parse(string html)
    {
        if (html.Length>2_500_000) throw new InvalidDataException("Wiki page too large.");
        var root=new Node("root");
        var stack=new List<Node>{root};
        foreach(Match m in Tokens.Matches(html))
        {
            var token=m.Value;
            if(token.StartsWith("<!--", StringComparison.Ordinal)) continue;
            var name=TagName.Match(token);
            if(!name.Success)
            {
                stack[^1].Children.Add(new("#text"){Text=WebUtility.HtmlDecode(token)});
                continue;
            }
            string tag=name.Groups[1].Value.ToLowerInvariant();
            if(token.StartsWith("</",StringComparison.Ordinal))
            {
                var at=stack.FindLastIndex(n=>n.Tag==tag);
                if(at>0) stack.RemoveRange(at,stack.Count-at);
                continue;
            }
            var node=new Node(tag){Hidden=Remove.Contains(tag)};
            foreach(Match a in Attr.Matches(token))
            {
                var value=WebUtility.HtmlDecode(a.Groups[2].Success?a.Groups[2].Value:a.Groups[3].Success?a.Groups[3].Value:a.Groups[4].Value);
                switch(a.Groups[1].Value.ToLowerInvariant())
                {
                    case "href": node.Href=value; break;
                    case "class": node.Class=value; node.Hidden |= value.Split(' ').Any(Noise.Contains); break;
                    case "style": node.Hidden |= value.Replace(" ","").Contains("display:none",StringComparison.OrdinalIgnoreCase); break;
                    case "aria-hidden": node.Hidden |= value=="true"; break;
                }
            }
            stack[^1].Children.Add(node);
            if(Void.Contains(tag) || token.EndsWith("/>",StringComparison.Ordinal)) continue;
            if(stack.Count>=128) throw new InvalidDataException("Wiki markup nesting limit.");
            stack.Add(node);
        }
        return root;
    }

    public static (string Summary,List<WikiSection> Sections) Convert(string html,Uri page,
        Func<string,WikiEntry?>? resolve = null)
    {
        var sections=new List<WikiSection>();
        var current=new WikiSection("intro","简介",[]);
        int skip=0, used=0,sectionNumber=0;
        string summary="";
        List<WikiInline> Runs(Node parent)
        {
            var runs=new List<WikiInline>();
            void Walk(Node n,bool bold,bool italic)
            {
                if(n.Hidden) return;
                if(n.Tag is "#text" or "br")
                {
                    var text=n.Tag=="br"?" ":Spaces.Replace(n.Text," ");
                    if(text.Length!=0) runs.Add(new TextInline(text,bold,italic));
                    return;
                }
                if(n.Tag=="a" && n.Href.Length>0 && !n.Href.StartsWith('#') &&
                    Uri.TryCreate(page,n.Href,out var uri) && uri.Scheme==Uri.UriSchemeHttps &&
                    string.Equals(uri.Host,page.Host,StringComparison.OrdinalIgnoreCase) &&
                    uri.AbsolutePath.IndexOf("/wiki/",StringComparison.Ordinal) is >=0 and var index)
                {
                    var title=Uri.UnescapeDataString(uri.AbsolutePath[(index+6)..]).Replace('_',' ');
                    var label=Clean(n.Content());
                    if(label.Length>0 && title.Length>0 && (!title.Contains(':') || title.StartsWith("指南:") || title.StartsWith("Guide:",StringComparison.OrdinalIgnoreCase)))
                    {
                        var matched=resolve?.Invoke(title);
                        runs.Add(new LinkInline(label,new(EntryId:matched?.Id,Title:title),matched?.PrimaryIcon));
                        return;
                    }
                }
                foreach(var child in n.Children) Walk(child,bold || n.Tag is "strong" or "b",italic || n.Tag is "em" or "i");
            }
            Walk(parent,false,false);
            return runs;
        }
        void Add(WikiBlock block,string text)
        {
            if(text.Length==0 || used+text.Length>24000 || current.Blocks.Count>=40) return;
            if(current.Blocks.Count==0) sections.Add(current);
            current.Blocks.Add(block);
            used+=text.Length;
        }
        void Visit(Node n)
        {
            if(n.Hidden || used>=24000) return;
            if(n.Tag.Length==2 && n.Tag[0]=='h' && n.Tag[1] is >= '1' and <= '6')
            {
                int level=n.Tag[1]-'0';
                if(skip>0 && level>skip) return;
                string heading=Clean(n.Content());
                skip=OmitHeadings.Contains(heading)?level:0;
                current=new WikiSection("s"+(++sectionNumber),heading,[],level);
            }
            else if(n.Tag is "p" or "blockquote")
            {
                if(skip>0) return;
                var text=Clean(n.Content());
                Add(new ParagraphBlock(Runs(n)),text);
                if(summary.Length==0 && text.Length>=8) summary=text[..Math.Min(500,text.Length)];
            }
            else if(n.Tag is "ul" or "ol")
            {
                if(skip>0) return;
                var items=n.Children.Where(c=>c.Tag=="li" && !c.Hidden).Take(30).Select(Runs).Where(r=>r.Count>0).ToList();
                if(items.Count>0) Add(new ListBlock(n.Tag=="ol",items),Clean(n.Content()));
            }
            else if(n.Tag=="table" && skip==0)
            {
                var rows=n.Children.SelectMany(c=>c.Tag is "tbody" or "thead" or "tfoot" ? c.Children : new List<Node>{c})
                    .Where(c=>c.Tag=="tr" && !c.Hidden).Select(r=>r.Children.Where(c=>(c.Tag is "th" or "td") && !c.Hidden).ToList())
                    .Where(c=>c.Count>0).Take(20).ToList();
                if(rows.Count==0) return;
                if(n.Class.Contains("infobox",StringComparison.OrdinalIgnoreCase))
                {
                    var facts=rows.Where(r=>r.Count==2).Select(r=>new InfoboxRow(Clean(r[0].Content()),Runs(r[1]))).ToList();
                    if(facts.Count>0) Add(new InfoboxBlock(facts),Clean(n.Content()));
                }
                else
                {
                    var headers=new List<string>();
                    if(rows[0].All(c=>c.Tag=="th")) { headers=rows[0].Select(c=>Clean(c.Content())).ToList(); rows.RemoveAt(0); }
                    if(rows.Count>0) Add(new TableBlock(headers,rows.Select(r=>r.Select(Runs).ToList()).ToList()),Clean(n.Content()));
                }
            }
            else foreach(var child in n.Children) Visit(child);
        }
        Visit(Parse(html));
        return (summary,sections);
    }
}
