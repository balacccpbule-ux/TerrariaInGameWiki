using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerrariaInGameWiki.UI;

namespace TerrariaInGameWiki;

// A NoSync client must not reserve a new network item ID. Only this one
// tagged sheet has custom behavior. Ordinary white paper planes stay vanilla.
internal sealed class WikiFieldNote : GlobalItem
{
    internal const int Carrier=ItemID.PaperAirplaneB;
    public override bool InstancePerEntity=>true;
    public override bool AppliesToEntity(Item entity,bool lateInstantiation)=>entity.type==Carrier;
    private bool marked;
    internal static string Title=>WikiL10n.T("百科 Tips","Wiki Tips");

    internal static bool IsNote(Item? item)=>item is {type:Carrier,IsAir:false} &&
        item.TryGetGlobalItem<WikiFieldNote>(out var note) && note.marked;

    internal static Item Create()
    {
        var item=new Item(Carrier,1);
        item.GetGlobalItem<WikiFieldNote>().Mark(item);
        return item;
    }

    private void Mark(Item item)
    {
        marked=true;
        item.SetNameOverride(Title);
        item.maxStack=1;
        item.consumable=false;
        item.damage=0;
        item.knockBack=0;
        item.shoot=ProjectileID.None;
        item.shootSpeed=0;
        item.useStyle=ItemUseStyleID.None;
        item.autoReuse=false;
        item.value=0;
        item.rare=ItemRarityID.Blue;
        item.material=false;
        item.UseSound=null;
    }

    public override void SaveData(Item item,TagCompound tag)
    {
        if(marked)tag["fieldNote"]=true;
    }
    public override void LoadData(Item item,TagCompound tag)
    {
        if(tag.GetBool("fieldNote"))Mark(item);
    }

    public override bool CanUseItem(Item item,Player player)=>!marked;
    public override bool CanStack(Item destination,Item source)=>!marked && !IsNote(source);
    public override bool CanResearch(Item item)=>!marked;
    public override bool CanRightClick(Item item)=>marked;
    public override bool ConsumeItem(Item item,Player player)=>!marked;
    public override void RightClick(Item item,Player player)
    {
        if(marked && !Main.dedServ && player.whoAmI==Main.myPlayer)
            ModContent.GetInstance<WikiUISystem>().ReadFieldNote();
    }
    public override void ModifyTooltips(Item item,List<TooltipLine> tooltips)
    {
        if(!marked)return;
        tooltips.RemoveAll(t=>t.Mod=="Terraria" && t.Name is not ("ItemName" or "Favorite" or "FavoriteDesc"));
        foreach(var line in tooltips)
            if(line.Mod=="Terraria" && line.Name=="ItemName")
            {
                line.Text=Title;
                line.OverrideColor=new Color(153,236,244);
            }
        void Line(string name,string text,Color color)=>tooltips.Add(new TooltipLine(Mod,name,text){OverrideColor=color});
        Line("Read",WikiL10n.T("背包内右键阅读，可反复查看","Right-click in your inventory to read again anytime."),new Color(255,225,142));
        string key=WikiKeybinds.Label(nameof(WikiKeybinds.InspectUnderCursor));
        string inspect=key==WikiL10n.T("未绑定","Unbound")
            ? WikiL10n.T("光标查词尚未绑定，可在模组配置中设置。","Set an Inspect key in Mod Config.")
            : WikiL10n.T($"指向物品，按 [{key}] 直接查词。",$"Point at an item and press [{key}] to inspect it.");
        Line("Inspect",inspect,new Color(217,234,255));
        string wiki=WikiKeybinds.Label(nameof(WikiKeybinds.ToggleWiki)),quick=WikiKeybinds.Label(nameof(WikiKeybinds.QuickSearch));
        Line("Keys",WikiL10n.T($"[{wiki}] 打开百科    [{quick}] 便携速查",$"[{wiki}] Wiki    [{quick}] Quick search"),new Color(146,222,245));
    }
    public override bool PreDrawInInventory(Item item,SpriteBatch spriteBatch,Vector2 position,Rectangle frame,
        Color drawColor,Color itemColor,Vector2 origin,float scale)
    {
        if(!marked)return true;
        FieldNoteArt.DrawIcon(spriteBatch,position,scale*2f,drawColor);
        return false;
    }
    public override bool PreDrawInWorld(Item item,SpriteBatch spriteBatch,Color lightColor,Color alphaColor,
        ref float rotation,ref float scale,int whoAmI)
    {
        if(!marked)return true;
        FieldNoteArt.DrawIcon(spriteBatch,item.Center-Main.screenPosition,scale*1.5f,lightColor);
        return false;
    }
}

internal sealed class FieldNotePlayer : ModPlayer
{
    private bool received;
    private bool pending;
    private int retry;
    public override void Initialize(){received=false;pending=false;retry=0;}
    public override void SaveData(TagCompound tag)
    {
        if(received)tag["received"]=true;
    }
    public override void LoadData(TagCompound tag)=>received=tag.GetBool("received");
    public override void OnEnterWorld()
    {
        pending=!received && !Main.dedServ && Player.whoAmI==Main.myPlayer;
        retry=0;
        if(pending)TryDeliver();
    }
    public override void PostUpdate()
    {
        if(pending && --retry<=0)TryDeliver();
    }

    private void TryDeliver()
    {
        retry=30;
        if(Main.dedServ || Main.gameMenu || Player.whoAmI!=Main.myPlayer || !Player.active || Player.dead)return;
        if(!Player.inventory.Any(WikiFieldNote.IsNote))
        {
            int slot=FieldNoteDelivery.FindSlot(Player.inventory.Length,i=>Player.inventory[i].IsAir);
            if(slot<0)return;
            var note=WikiFieldNote.Create();
            Player.inventory[slot]=note;
            note.newAndShiny=true;
            note.NetStateChanged();
            Main.NewText(WikiL10n.T($"背包里多了一张「{WikiFieldNote.Title}」，右键阅读或设置快捷键。",
                $"Right-click {WikiFieldNote.Title} in your inventory to read the tips or change your key bindings."),new Color(255,223,145));
        }
        received=true;
        pending=false;
    }
}
