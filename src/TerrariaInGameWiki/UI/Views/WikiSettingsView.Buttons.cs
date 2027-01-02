using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiSettingsView
{
    private void LiteSwitch()
    {
        bool light=WikiButtonsUI.Light;
        Option(L("轻便模式","Lite mode"),
            section==Section.General
                ? L("精简界面。到「按钮」可分别调整两套布局。","Simplify the UI. Customize each layout in Buttons.")
                : L("两套布局分别保存。隐藏按钮不会删除数据或关闭快捷键。","Both layouts are saved. Hidden buttons keep their data and hotkeys."),
            light,()=>ToggleLite());
    }

    internal string ToggleLite()
    {
        var config=ModContent.GetInstance<WikiClientConfig>();
        var pending=(WikiClientConfig)ConfigManager.GeneratePopulatedClone(config);
        pending.LightweightMode=!WikiButtonsUI.Light;
        notice=L("未能保存布局","Could not save layout");
        try{
            if(config.SaveChanges(pending)==ConfigSaveResult.Success)
                notice=pending.LightweightMode?L("已切换到轻便布局","Lite layout active"):L("已切换到常规布局","Regular layout active");
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        rebuild=true;
        return notice;
    }

    private void ChangeButton(WikiButton option)
    {
        try{
            WikiButtonsUI.Change(option);
            notice=option==WikiButton.None?L("当前布局已重置","Layout reset"):L("已保存","Saved");
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            notice=L("未能保存布局","Could not save layout");
        }
        rebuild=true;
    }

    private void ButtonSettings()
    {
        LiteSwitch();
        var config=ModContent.GetInstance<WikiClientConfig>();
        Option(L("并排对比提示","Comparison hint"),
            L("每次进世界提示一次。关掉后，仍可按住 Shift 左键点其他标签并排对比。",
              "Show the tip once per world visit. Shift-click another tab to compare even when this is off."),
            config.ShowComparisonHint,()=>{
                var next=(WikiClientConfig)ConfigManager.GeneratePopulatedClone(config);
                next.ShowComparisonHint=!config.ShowComparisonHint;
                try {
                    notice=config.SaveChanges(next)==ConfigSaveResult.Success ? L("已保存","Saved") : L("保存失败","Could not save");
                } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                    notice=L("保存失败","Could not save");
                }
            });
        var prefs=WikiButtonsUI.Reading;
        void Store(Action change)
        {
            change();
            notice=prefs.SaveFailed?L("仅在本次游戏中生效","Saved for this session only"):L("已保存","Saved");
            rebuild=true;
        }
        Option(L("收起不常用工具","Fold unused tools"),
            L("浏览 20 件物品没用过的辅助按钮移到「更多工具」，点一次就回到原位。","After 20 item views, unused shortcuts move to More tools. Use one to bring it back."),
            prefs.AutoFold,()=>Store(prefs.ToggleFold));
        Option(L("快捷键提示","Shortcut tips"),L("重复操作时提示一次，不记录搜索内容。","Show one tip after repeated actions. Searches are not recorded."),
            prefs.Shortcuts,()=>Store(prefs.ToggleHints));
        Buttons((L("重置提示和收纳记录","Reset tips and usage"),()=>Store(prefs.Reset)));
        var shown=WikiButtonsUI.Visible;
        int columns=lastWidth>=900?3:lastWidth>=520?2:1;
        void Group(string title,params (WikiButton Key,string Name)[] options)
        {
            list.Add(new ButtonGroupTitle(title));
            for(int i=0;i<options.Length;i+=columns){
                var row=AdventureLayout.Row(38);
                for(int j=0;j<columns && i+j<options.Length;j++){
                    var (key,name)=options[i+j];
                    var tile=new ButtonToggle(key,name,(shown&key)!=0,()=>ChangeButton(key));
                    tile.Width.Set(-5,1f/columns);
                    tile.Height.Set(38,0);
                    tile.Left.Set(0,(float)j/columns);
                    row.Append(tile);
                }
                list.Add(row);
            }
        }
        Group(L("导航与规划板","Navigation and planner"),
            (WikiButton.Progression,L("时期推荐","Tier Guide")),(WikiButton.Todo,L("待办任务","Todo")),
            (WikiButton.Planner,L("规划板","Planner")),(WikiButton.Ai,"AI"),(WikiButton.TeamTasks,L("同队分工","Team tasks")));
        Group(L("物品与词条","Item and entry actions"),
            (WikiButton.AddTask,L("加入待办","Add task")),(WikiButton.TrackRecipe,L("追踪配方","Track recipe")),
            (WikiButton.BuildTree,L("生成规划图","Build tree")),(WikiButton.UsesTree,L("用途树","Uses tree")),
            (WikiButton.StockDetails,L("库存详情","Stock details")));
        Group(L("查询与手册","Lookup and field guide"),
            (WikiButton.CraftCheck,L("合成诊断","Craft check")),(WikiButton.Locate,L("库存定位","Locate")),
            (WikiButton.Sources,L("来源追溯","Find source")),(WikiButton.FieldGuide,L("随身手册与目标浮窗","Field guide and goal HUD")),
            (WikiButton.Compare,L("装备对比","Compare gear")),(WikiButton.Notes,L("攻略分享","Share guides")));
        Group(L("模组词条","Mod entries"),
            (WikiButton.ModHome,L("模组首页","Mod home")),(WikiButton.TermsMode,L("译名切换与翻译说明","Names and tooltips")),
            (WikiButton.EditTerms,L("修正译名","Edit terms")),(WikiButton.AskGuide,L("问向导","Ask AI")),
            (WikiButton.Insight,L("AI 解读","AI tips")));
        Text(L("AI 按钮仍需启用相应功能。联机按钮仅在满足条件时出现。","AI and multiplayer buttons appear only when available."));
        if(WikiButtonsUI.Customized)
            Buttons((L("恢复当前布局默认值","Reset current layout"),()=>ChangeButton(WikiButton.None)));
    }

    private sealed class ButtonGroupTitle:UIElement
    {
        private readonly string text;
        internal ButtonGroupTitle(string text)
        {
            this.text=text;
            Width.Set(0,1);Height.Set(25,0);
        }
        protected override void DrawSelf(SpriteBatch sb)
        {
            var b=GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawBorderedText(sb,text,new(b.X+5,b.Y+3),VanillaWikiTheme.AccentGold,.77f);
        }
    }

    private sealed class ButtonToggle(WikiButton key,string label,bool on,Action toggle):UIElement
    {
        internal WikiButton Key=>key;
        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            if(AdventureLayout.ContainsVisible(this,evt.MousePosition.ToPoint()))toggle();
        }
        protected override void DrawSelf(SpriteBatch sb)
        {
            var b=GetDimensions().ToRectangle();
            var frame=VanillaWikiTheme.WindowBorder;
            VanillaWikiTheme.DrawVanillaBox(sb,b,IsMouseHovering?VanillaWikiTheme.CardHover:VanillaWikiTheme.CardAltBg,
                IsMouseHovering?VanillaWikiTheme.LinkColor:frame);
            float scale=Math.Min(.77f,(b.Width-76)/Math.Max(1f,VanillaWikiTheme.MeasureText(label,1).X));
            VanillaWikiTheme.DrawBorderedText(sb,label,new(b.X+12,b.Y+9),on?VanillaWikiTheme.TextPrimary:VanillaWikiTheme.TextMuted,scale);
            var track=new Rectangle(b.Right-52,b.Y+9,41,20);
            VanillaWikiTheme.DrawVanillaBox(sb,track,on?new Color(32,123,112):VanillaWikiTheme.InputBg,frame);
            VanillaWikiTheme.DrawVanillaBox(sb,new Rectangle(track.X+(on?24:3),track.Y+3,14,14),
                on?new Color(143,245,199):VanillaWikiTheme.TextMuted,frame);
        }
    }
}
