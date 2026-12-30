using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ModLoader;
using Terraria.ObjectData;

namespace TerrariaInGameWiki;

public sealed class WikiBuffHover : GlobalBuff
{
    private static int hovered;
    private static ulong tick;
    private static Rectangle bounds;
    public override void PostDraw(SpriteBatch spriteBatch,int type,int buffIndex,BuffDrawParams drawParams)
    {
        if(!drawParams.MouseRectangle.Contains(Main.mouseX,Main.mouseY)) return;
        hovered=type; tick=Main.GameUpdateCount; bounds=drawParams.MouseRectangle;
    }
    internal static int Current => hovered>0 && Main.GameUpdateCount-tick<=1 &&
        bounds.Contains(Main.mouseX,Main.mouseY) ? hovered : 0;
}

internal sealed class CursorResolver(RecipeIndex recipes) : IContextResolver
{
    // The closed inventory's hotbar only sets hoverItemName. Resolve the visible
    // slot directly, including while locked, without switching the held item.
    internal static Terraria.Item? UiItem(out bool overHotbar)
    {
        overHotbar = false;
        if (!Main.playerInventory && !Main.hideUI && !Main.mapFullscreen &&
            !Main.LocalPlayer.ghost && TextureAssets.InventoryBack is { IsLoaded:true } background)
        {
            var frame = background.Value;
            int slot = WikiInteraction.HotbarSlot(PlayerInput.MouseX, PlayerInput.MouseY, Main.UIScale,
                Main.hotbarScale, frame.Width, frame.Height);
            if (slot >= 0)
            {
                overHotbar = true;
                return Main.LocalPlayer.inventory[slot];
            }
        }
        return Main.HoverItem;
    }

    private static ContextResolveResult Item(int id,string origin) =>
        new(new(ItemId:id),new(WikiIconKind.Item,RuntimeId:id),origin);

    public ContextResolveResult? ResolveUnderCursor()
    {
        if(Main.dedServ || Main.gameMenu) return null;
        if(UiItem(out bool overHotbar) is { IsAir:false } item) return Item(item.type,overHotbar?"hotbar":"item");
        if(overHotbar) return null; // Empty slots still cover the world.
        if(WikiBuffHover.Current is >0 and var buff) return new(new(BuffId:buff),new(WikiIconKind.Buff,RuntimeId:buff),"buff");
        if(Main.LocalPlayer.mouseInterface) return null;
        var mouse=Main.MouseWorld;
        NPC? best=null;
        int bestPriority=-1;
        float bestDistance=float.MaxValue;
        foreach(var npc in Main.ActiveNPCs)
        {
            if(!npc.Hitbox.Contains(mouse.ToPoint())) continue;
            int priority=npc.boss ? 2 : npc.townNPC || npc.friendly ? 1 : 0;
            float distance=Vector2.DistanceSquared(mouse,npc.Center);
            if(priority<bestPriority || priority==bestPriority && distance>=bestDistance) continue;
            best=npc; bestPriority=priority; bestDistance=distance;
        }
        if(best is not null) return new(new(NpcId:best.type),new(WikiIconKind.Npc,RuntimeId:best.type),"npc");
        Item? bestDrop = null;
        float bestDropDist = float.MaxValue;
        for (int i = 0; i < Main.maxItems; i++)
        {
            Item dropItem = Main.item[i];
            if (dropItem is not { active: true, IsAir: false }) continue;
            Rectangle expanded = dropItem.Hitbox;
            expanded.Inflate(8, 8);
            if (!expanded.Contains(mouse.ToPoint())) continue;
            float d = Vector2.DistanceSquared(mouse, dropItem.Center);
            if (d < bestDropDist) { bestDrop = dropItem; bestDropDist = d; }
        }
        if (bestDrop is not null) return Item(bestDrop.type, "world-item");
        var point=mouse.ToTileCoordinates();
        if(!WorldGen.InWorld(point.X,point.Y,1)) return null;
        var tile=Main.tile[point.X,point.Y];
        if(tile.HasTile)
        {
            int style=Math.Max(0,TileObjectData.GetTileStyle(tile));
            if(recipes.TileItems.TryGetValue((tile.TileType,style),out var placed)) return Item(placed,"tile");
            int drop=TileLoader.GetItemDropFromTypeAndStyle(tile.TileType,style);
            if(drop>0) return Item(drop,"tile");
            return new(new(TileId:tile.TileType),new(WikiIconKind.Tile,RuntimeId:tile.TileType),"tile");
        }
        return recipes.WallItems.TryGetValue(tile.WallType,out var wall) ? Item(wall,"wall") : null;
    }
}
