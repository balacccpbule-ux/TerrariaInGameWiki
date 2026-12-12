global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Linq;
using Terraria.ModLoader;

namespace TerrariaInGameWiki;

public sealed class TerrariaInGameWiki : Mod
{
    public override void Load() => WikiL10n.IsChineseProvider = () => RuntimeNames.Chinese;
    public override void Unload() => WikiL10n.IsChineseProvider = null;

    public override void HandlePacket(BinaryReader reader, int whoAmI) =>
        WikiMultiplayerSync.HandlePacket(this, reader, whoAmI);
}
