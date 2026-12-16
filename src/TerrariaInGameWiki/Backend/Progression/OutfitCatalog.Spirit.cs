namespace TerrariaInGameWiki;

internal static partial class OutfitCatalog
{
    // Spirit Classic does not need a boss-call dependency. Treat its side drops
    // as optional alternatives, and keep vanilla lunar goals after Moon Lord.
    private static OutfitPreset Spirit(WorldProgressSnapshot world,string role,bool expert)
    {
        int s=(int)world.CurrentStage;
        var r=new Route(SpiritId,world,role,expert);
        string Pick(string row)=>row.Split(' ')[r.Job];
        string main=Pick(s switch {
            0=>"IcySpear FrostSpine HowlingScepter JellyfishStaff",
            1=>"BismiteChakra BismiteBow BismiteStaff BismiteSummonStaff",
            2=>"CryoSword CryoGun CryoStaff FierySummonStaff",
            3=>"CurseBreaker StarBow AdamantiteStaff EternalAsh",
            4=>"SpiritSaber SpiritGun SpiritWand SoulDagger",
            5=>"Terravolt SpectreKnife TrueHallowedStaff SoulDagger",
            6=>"ShellHammer Swordsplosion TerraStaff EngineeringRod",
            _=>"RagingSunblade KineticRailgun RealityQuill StarlightStaff"
        });
        string note=s switch {
            0=>"雪地收集碎片，召唤师可以先收集珊瑚和荧光棒。铋华材料可查对应掉落。",
            1=>"已有铋华材料时优先做本职业主手。海洋掉落可以做备用武器，出发前先留一个机动位。",
            2=>"冰晶路线先检查矿石和地牢手枪。召唤师可走地狱材料路线，已有更好的主手就只补备用。",
            3=>"优先利用已有困难模式矿种，缺材料时先看原版备选。魂灵群系尚未形成时不用急着找魂灵锭。",
            4=>"到魂灵群系找矿和灵魂碎片。近战可以补魂灵整套，其他职业保留专精防具。",
            5 or 6=>"地牢与事件掉落只作可选目标。优先改善机动，缺少火星入侵掉落时可选库存中的替代品。",
            7=>"先收集本职业对应的四柱碎片，月球装备与魂灵武器可互换。",
            _=>"魂灵经典版以四柱武器作备选。月后保留原版主力套装，不必回头补齐低阶材料。"
        };
        if(s<3)
        {
            r.Gear(Utility,s==0?"BismiteShield":"PendantOfTheOcean");
            if(s==0)r.Gear(Reserve,Pick("BismiteSpear BismiteBow BismiteStaff FairyWhistleItem"));
            else r.Gear(Reserve,Pick("ReefSpear ClawCannon UrchinStaff SkullSentry"));
            if(s<2)r.Set("BismiteHelmet BismiteChestplate BismiteLeggings");
            else if(r.Job==0)r.Set("CryoliteHead CryoliteBody CryoliteLegs");
        }
        if(s==3 && r.Job==2)main+=" TitaniumStaff PalladiumStaff CobaltStaff";
        if(s is 4 or 5)
        {
            r.Gear(Flight,"SpiritWings");
            if(r.Job==0)r.Set("SpiritHeadgear SpiritBodyArmor SpiritLeggings");
        }
        if(s is 5 or 6)r.Gear(Flight,"SkarmoryWings");
        if(s<8)r.Gear(MainHand,main);
        else r.Gear(Reserve,main);
        string phase=new[]{"雪地","铋华","冰晶","肉后","魂灵矿","地牢","事件","四柱","月后备选"}[s];
        return r.Done("魂灵 · "+phase,note);
    }
}
