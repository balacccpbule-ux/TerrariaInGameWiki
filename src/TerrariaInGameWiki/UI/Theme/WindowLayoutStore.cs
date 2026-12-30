using System;
using System.IO;
using System.Text.Json;
using Terraria;

namespace TerrariaInGameWiki.UI;

internal sealed record WindowLayoutState(
    bool HasSavedBounds = false,
    float X = 100f,
    float Y = 80f,
    float Width = 1080f,
    float Height = 650f,
    bool IsMaximized = false,
    float RestoreX = 100f,
    float RestoreY = 80f,
    float RestoreWidth = 1080f,
    float RestoreHeight = 650f,
    float TrailWidth = 324f,
    bool TrailCollapsed = false,
    int TrailSizeTier = 2,
    int PlannerSizeTier = 2,
    bool HasQuickPos = false,
    float QuickX = 0f,
    float QuickY = 0f,
    bool HasAiBounds = false,
    float AiX = 120f,
    float AiY = 70f,
    float AiWidth = 540f,
    float AiHeight = 560f,
    bool? AutoTrailWidth = null);

internal static class WindowLayoutStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private static readonly object Gate=new();
    private static readonly Dictionary<string,WindowLayoutState> Pending=new(StringComparer.OrdinalIgnoreCase);
    private static System.Threading.Timer? timer;

    private static string LayoutPath =>
        Path.Combine(Main.SavePath, "TerrariaInGameWiki", "window_layout.json");

    public static WindowLayoutState Load()
    {
        try
        {
            string path = LayoutPath;
            lock(Gate)if(Pending.TryGetValue(path,out var latest))return latest;
            if (!File.Exists(path))
                return new WindowLayoutState();
            WindowLayoutState? loaded = JsonSerializer.Deserialize<WindowLayoutState>(File.ReadAllText(path));
            if (loaded is null)
                return new WindowLayoutState();
            return loaded with
            {
                TrailSizeTier = Math.Clamp(loaded.TrailSizeTier, 1, 3),
                PlannerSizeTier = Math.Clamp(loaded.PlannerSizeTier, 1, 3),
                TrailWidth = Math.Clamp(loaded.TrailWidth, 200f, 640f)
            };
        }
        catch
        {
            return new WindowLayoutState();
        }
    }

    public static void Save(WindowLayoutState state)
    {
        lock(Gate)
        {
            Pending[LayoutPath]=state;
            timer??=new System.Threading.Timer(_=>Flush(),null,-1,-1);
            timer.Change(280,-1);
        }
    }

    internal static void Flush()
    {
        lock(Gate)
        {
            foreach(var (path,state) in Pending.ToArray())
            {
                try{WikiFiles.WriteJson(path,state,JsonOpts);Pending.Remove(path);}
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
                {Terraria.ModLoader.ModContent.GetInstance<global::TerrariaInGameWiki.TerrariaInGameWiki>().Logger.Warn("百科窗口位置未保存："+ex.Message);}
            }
        }
    }
}
