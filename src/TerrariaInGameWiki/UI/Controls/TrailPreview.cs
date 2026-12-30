using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

/// <summary>Read-only item summary. No navigation, network or translation request until the player opens the entry.</summary>
internal sealed class TrailPreview : UIElement
{
    internal readonly WikiEntry Entry;
    private readonly Action open;
    private readonly Action close;
    private readonly List<ExplorationTrailSidebar.TrailNode> peers;
    private readonly Action<string,bool> pick;
    private readonly List<(Rectangle Rect,string Id)> choices = [];
    private readonly List<(string Text, Color Color)> lines = [];
    private int oldWidth, first, page;
    internal int FirstLine { get => first; set => first = Math.Max(0,value); }
    private const int LineHeight = 20;

    internal TrailPreview(WikiEntry entry, Action open, Action close,
        List<ExplorationTrailSidebar.TrailNode> peers, Action<string,bool> pick)
    {
        Entry = entry;
        this.open = open;
        this.close = close;
        this.peers = peers;
        this.pick = pick;
    }

    internal static WikiEntry DisplayEntry(WikiEntry entry, WikiFacade? facade)
    {
        if (facade == null) return entry;
        if (facade.Translator.Inspect(entry)?.Entry is {} translated) return translated;
        if (WikiL10n.IsChinese || !LocalArticle.HasChineseSource(entry)) return entry;
        return LocalArticle.Preview(entry,facade.Repository,facade.PlanningMaterials(),facade.TileDisplayName)
            ?? entry with { Summary = "", Sections = [] };
    }

    private void ArrangeText(int width)
    {
        if (width == oldWidth) return;
        oldWidth = width;
        lines.Clear();
        var stat = new Color(151, 228, 242);
        void Add(string text, Color color)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            foreach (var s in AdventureLayout.WrapWords(text.Trim(), Math.Max(48,width - 26), .75f))
                if (!string.IsNullOrWhiteSpace(s)) lines.Add((s,color));
        }
        if (VanillaWikiTheme.MeasureText(Entry.Title,.81f).X > width-88) Add(Entry.Title, WikiChrome.Gold);
        List<string> facts = [];
        if (Entry.RuntimeData?.Item is { } item)
        {
            if (item.Damage > 0) facts.Add(WikiUi.Format("伤害 {0}", "Damage {0}", item.Damage));
            if (item.Defense > 0) facts.Add(WikiUi.Format("防御 {0}", "Defense {0}", item.Defense));
            if (item.Crit > 0) facts.Add(WikiUi.Format("暴击 {0}%", "Crit {0}%", item.Crit));
            if (item.Knockback > 0) facts.Add(WikiUi.Format("击退 {0}", "Knockback {0}", item.Knockback.ToString("0.##")));
            if (item.UseTime > 0 && (item.Damage > 0 || item.Category == WikiItemCategory.Tool)) facts.Add(WikiUi.Format("使用时间 {0}", "Use time {0}", item.UseTime));
            if (facts.Count == 0)
            {
                if (item.CraftedFrom.Count > 0) facts.Add(WikiUi.Format("配方 {0}", "Recipes {0}", item.CraftedFrom.Count));
                if (item.UsedIn.Count > 0) facts.Add(WikiUi.Format("可制作 {0} 种物品", "Crafts {0} items", RecipeProduct.Group(item.UsedIn).Count));
            }
            Add(string.Join("  ·  ", facts), stat);
            Add(string.Join("\n",item.Tooltip), VanillaWikiTheme.TextPrimary);
        }
        else if (Entry.RuntimeData?.Npc is { } npc)
            Add(WikiUi.Format("生命 {0}  ·  伤害 {1}  ·  防御 {2}", "HP {0}  ·  Damage {1}  ·  Defense {2}", npc.LifeMax, npc.Damage, npc.Defense), stat);
        string summary = Entry.Summary.Trim();
        if (Entry.RuntimeData?.Item?.Tooltip.Count > 0 && summary.StartsWith("中文 Wiki",StringComparison.Ordinal)) summary = "";
        if (summary.Length > 650) summary = summary[..650] + "…";
        if (!string.IsNullOrEmpty(summary) && !(Entry.RuntimeData?.Item?.Tooltip.Contains(summary) ?? false))
            Add(summary, VanillaWikiTheme.TextSecondary);
        if (lines.Count == 0) Add(Entry.Title, VanillaWikiTheme.TextPrimary);
    }

    private static Rectangle CloseRect(Rectangle r) => new(r.Right - 31, r.Top + 7, 24, 24);
    private static Rectangle OpenRect(Rectangle r) => new(r.Left + 8, r.Bottom - 31, r.Width - 16, 24);
    public override void LeftClick(UIMouseEvent evt)
    {
        var r = GetDimensions().ToRectangle();
        var p = evt.MousePosition.ToPoint();
        if (choices.FirstOrDefault(c=>c.Rect.Contains(p)).Id is { } id) pick(id,false);
        else if (CloseRect(r).Contains(p)) close();
        else if (OpenRect(r).Contains(p)) open();
        else if (p.X >= r.Right - 16)
            first = Math.Clamp(first + (p.Y > r.Center.Y ? page : -page), 0, Math.Max(0, lines.Count - page));
    }

    public override void RightClick(UIMouseEvent evt)
    {
        var p = evt.MousePosition.ToPoint();
        if (choices.FirstOrDefault(c=>c.Rect.Contains(p)).Id is { } id) pick(id,true);
    }

    public override void ScrollWheel(UIScrollWheelEvent evt)
    {
        first = Math.Clamp(first - Math.Sign(evt.ScrollWheelValue) * 2, 0, Math.Max(0, lines.Count - page));
    }

    protected override void DrawSelf(SpriteBatch sb)
    {
        var r = GetDimensions().ToRectangle();
        var mouse = Main.MouseScreen.ToPoint();
        VanillaWikiTheme.DrawVanillaBox(sb, r, VanillaWikiTheme.HeaderBg, WikiChrome.Steel);
        VanillaWikiTheme.DrawNativeIcon(sb, Entry.PrimaryIcon, new Rectangle(r.X + 8,r.Y + 8,36,36), drawSlotFrame:true);
        string name = SourcePresentation.Fit(Entry.Title, r.Width-88, .81f);
        VanillaWikiTheme.DrawBorderedText(sb,name,new(r.X+51,r.Y+6),WikiChrome.Gold,.81f);
        string kind = Entry.RuntimeData?.Item is { Damage: > 0 } it ? it.DamageType : "";
        string source = WikiUi.T("速览","Preview") + " · " + (string.IsNullOrWhiteSpace(kind) ? Entry.SourceMod : kind);
        VanillaWikiTheme.DrawBorderedText(sb,SourcePresentation.Fit(source,r.Width-86,.66f),new(r.X+51,r.Y+27),VanillaWikiTheme.TextSecondary,.66f);
        var px = TextureAssets.MagicPixel.Value;
        sb.Draw(px, new Rectangle(r.Left+9,r.Top+49,r.Width-18,1),VanillaWikiTheme.DividerColor);
        ArrangeText(r.Width);
        // Sibling shortcuts stay in reach even when a focused node fills the canvas.
        choices.Clear();
        int top = 53;
        if (peers.Count > 1)
        {
            int count = Math.Min(peers.Count,Math.Max(1,(r.Width-16)/34));
            int start = Math.Clamp(peers.FindIndex(n=>n.EntryId==Entry.Id)-count/2,0,peers.Count-count);
            for (int i=0;i<count;i++)
            {
                var peer = peers[start+i];
                var box = new Rectangle(r.Left+9+i*34,r.Y+top,30,30);
                choices.Add((box,peer.EntryId));
                VanillaWikiTheme.DrawNativeIcon(sb,peer.Icon,box,drawSlotFrame:true,
                    goldenSlot:peer.EntryId==Entry.Id || box.Contains(mouse));
            }
            top += 36;
        }
        page = Math.Max(1, (r.Height-top-36) / LineHeight);
        first = Math.Min(first, Math.Max(0, lines.Count - page));
        for (int i = 0; i < page && first+i < lines.Count; ++i)
        {
            var line = lines[first+i];
            VanillaWikiTheme.DrawBorderedText(sb,line.Text,new(r.X+10,r.Y+top+LineHeight*i),line.Color,.75f);
        }
        if (lines.Count > page)
        {
            int height = page*LineHeight, thumb = Math.Max(6, height*page/lines.Count);
            sb.Draw(px, new Rectangle(r.Right-8, r.Y+top,3,height),VanillaWikiTheme.DividerColor);
            sb.Draw(px, new Rectangle(r.Right-8, r.Y+top+(height-thumb)*first/(lines.Count-page),3,thumb),WikiChrome.Steel);
        }
        void Button(Rectangle b, string text)
        {
            WikiChrome.Button(sb,b,true,b.Contains(mouse),false);
            WikiChrome.Label(sb,text,b,b.Contains(mouse)?WikiChrome.Gold:VanillaWikiTheme.TextPrimary,.73f);
        }
        Button(CloseRect(r), "×");
        Button(OpenRect(r),WikiUi.T("查看完整词条", "Open full entry"));
    }
}
