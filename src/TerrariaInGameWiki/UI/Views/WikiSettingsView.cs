using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.OS;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed class WikiSettingsView:UIElement
{
    private readonly UIList list=new(){ListPadding=5};
    private readonly UIScrollbar scroll=new();
    private readonly Dictionary<string,VanillaSearchInput> fields=[];
    private readonly HashSet<string> dirty=[];
    private bool locked=true,rebuild=true,wasFocused;
    private string? editingPersona;
    private DateTimeOffset editTime;
    private int lastWidth;
    private string notice="";
    private WikiKeyboardEditor? keyboardEditor;
    internal bool CapturingKey=>keyboardEditor?.Capturing==true;
    internal void CancelKeyCapture()=>keyboardEditor?.Cancel();
    private AdventureButton? batchButton;
    private UIText? batchProgress;
    internal bool Focused=>fields.Values.Any(f=>f.Focused);
    private AiPlannerSettings Settings=>AdventureChat.Settings;
    private static string L(string zh,string en)=>WikiL10n.T(zh,en);

    internal WikiSettingsView()
    {
        list.Width.Set(-40,1);list.Height.Set(-32,1);list.Top.Set(6,0);list.Left.Set(10,0);
        scroll.Left.Set(-24,1);scroll.Height.Set(-38,1);scroll.Top.Set(8,0);
        Append(list);Append(scroll);list.SetScrollbar(scroll);
    }
    internal void Leave()
    {
        keyboardEditor?.Cancel();
        Commit();foreach(var f in fields.Values)f.Blur();
        locked=true;wasFocused=false;dirty.Clear();editingPersona=null;rebuild=true;
    }
    internal void Open(){locked=true;rebuild=true;notice="";}
    private void Save(AiPlannerSettings s,bool clear=false)
    {
        AdventureChat.Save(s,clear);notice=L("已更新","Saved");
    }
    private void Field(string key,string label,string value,bool secret=false)
    {
        var row=AdventureLayout.Row();
        AdventureLayout.Place(row,new UIText(label,0.74f),2,7,118,24);
        var box=new VanillaSearchInput{Placeholder=label,MaskText=secret,ReadOnly=locked};
        box.SetText(value,false);fields[key]=box;
        box.OnTextChanged+=_=>{dirty.Add(key);editTime=DateTimeOffset.UtcNow;};
        box.OnSubmitted+=_=>Leave();
        AdventureLayout.Place(row,box,120,0,Math.Max(90,lastWidth-172),30);list.Add(row);
    }
    private void Text(string text)
    {
        var line=new InlineFlowElement([new TextInline(text)],_=>{},0.74f);
        line.Reflow(Math.Max(160,lastWidth-54));list.Add(line);
    }
    private void Buttons(params (string Text,Action Run)[] buttons)
    {
        var row=AdventureLayout.Row();float x=0;
        foreach(var (label,action) in buttons)
        {
            float w=Math.Max(66,VanillaWikiTheme.MeasureText(label,0.72f).X+20);
            if(x>0 && x+w>lastWidth-50){list.Add(row);row=AdventureLayout.Row();x=0;}
            AdventureLayout.Button(row,x,w,label,action);x+=w+5;
        }
        list.Add(row);
    }
    private static bool Endpoint(string text)=>Uri.TryCreate(text,UriKind.Absolute,out var uri) &&
        uri.UserInfo.Length==0 && uri.Fragment.Length==0 && uri.Host.Length>0 &&
        (uri.Scheme=="https" && (uri.Host.Contains('.') || uri.IsLoopback) || uri.Scheme=="http" && uri.IsLoopback);

    private void Commit()
    {
        if(locked || dirty.Count==0 || fields.Values.Any(f=>f.ImeOwnsKeys))return;
        var s=Settings;
        string Value(string k)=>fields[k].Text.Trim();
        bool change=false;
        foreach(var k in dirty.ToArray())
        {
            string v=Value(k);
            switch(k)
            {
                case "visitPeriod" or "visitCount" or "visitWindow":
                    var visits=AiVisitPlayer.Current;
                    int min=k=="visitWindow"?0:1,max=k=="visitCount"?AiVisitLimit.MaxVisits:AiVisitLimit.MaxMinutes;
                    if(visits==null || !int.TryParse(v,out int value) || value<min || value>max){notice=L($"请输入 {min}–{max} 的整数。",$"Enter an integer ({min}-{max}).");continue;}
                    visits.Configure(k=="visitPeriod"?value:visits.Period,k=="visitCount"?value:visits.Allowance,k=="visitWindow"?value:visits.Window);
                    dirty.Remove(k);notice=L("使用限制已更新","Usage limits updated");continue;
                case "endpoint":
                    string norm=AiProviderImporter.NormalizeEndpoint(v,s.ProviderPreset);
                    if(!Endpoint(norm)){notice=L("端点格式无效（远程需 HTTPS，本机可用 HTTP）","Invalid endpoint (HTTPS for remote, HTTP for localhost)");continue;}
                    var matched=AiProviderImporter.MatchPresetByEndpoint(norm);
                    s=s with {EndpointUrl=norm,ProviderPreset=matched?.Id??s.ProviderPreset};
                    break;
                case "model" when v.Length>0:s=s with {Model=v};break;
                case "key" when v.Length>0 && !dirty.Contains("endpoint"):s=s with {ApiKey=v};break;
                case "context" when int.TryParse(v,out int c) && c is >=12 and <=100:s=s with {ContextWindowMessages=c};break;
                case "output" when int.TryParse(v,out int n) && n is >=1024 and <=16384:s=s with {MaxOutputTokens=n};break;
                case "name":case "description":case "prompt":continue;
                default:notice=L("编辑中的值尚未生效","Value not yet valid");continue;
            }
            dirty.Remove(k);change=true;
        }
        if(change)
        {
            Save(s);
            if(!dirty.Contains("key"))fields["key"].SetText(Settings.ApiKey,false);
            if(!dirty.Contains("endpoint"))fields["endpoint"].SetText(Settings.EndpointUrl,false);
        }
        if(editingPersona!=null && dirty.Overlaps(new[]{"name","description","prompt"}) && Value("name").Length>0)
        {
            AdventureChat.Facade!.AiPlanner.UpsertCustomPersona(new(editingPersona,Value("name"),Value("description"),Value("prompt")));
            AdventureChat.ReloadSettings();dirty.ExceptWith(new[]{"name","description","prompt"});notice=L("角色已更新","Persona updated");
        }
    }
    private void Preset(string name)
    {
        if(locked)return;Commit();var p=AiPlannerPresets.GetPreset(name);
        Save(Settings with {ProviderPreset=p.ProviderPreset,EndpointUrl=p.EndpointUrl,Model=p.Model,ApiKey=""});
        dirty.Clear();rebuild=true;
    }
    private void ImportFromClipboard()
    {
        try
        {
            string clip=Platform.Get<IClipboard>().Value ?? "";
            if(AiProviderImporter.TryImport(clip,Settings,out var updated,out string summary))
            {
                Save(updated,clear:false);
                dirty.Clear();
                notice=summary;
                rebuild=true;
            }
            else notice=summary;
        }
        catch(Exception)
        {
            notice=L("无法读取系统剪贴板。","Unable to read clipboard.");
        }
    }
    private void ExportToClipboard()
    {
        try
        {
            Platform.Get<IClipboard>().Value=AiProviderImporter.ExportTemplateJson(Settings,includeKey:false);
            notice=L("已复制配置模板到剪贴板（不含密钥）","Copied provider template JSON to clipboard (key omitted)");
        }
        catch(Exception)
        {
            notice=L("无法写入系统剪贴板。","Unable to write clipboard.");
        }
    }

    private void Build()
    {
        foreach(var f in fields.Values)f.Blur();fields.Clear();list.Clear();var s=Settings;
        var config=ModContent.GetInstance<WikiClientConfig>();
        keyboardEditor=new WikiKeyboardEditor();list.Add(keyboardEditor);
        Buttons(
            (s.AiEnabled?L("AI 助手：开","AI Guide: ON"):L("AI 助手：关","AI Guide: OFF"),()=>{Save(Settings with {AiEnabled=!Settings.AiEnabled});rebuild=true;}),
            (s.StoryPlayMode?L("剧情防剧透：开","Spoiler Guard: ON"):L("剧情防剧透：关","Spoiler Guard: OFF"),()=>{Save(Settings with {StoryPlayMode=!Settings.StoryPlayMode});rebuild=true;}),
            (config.ShowTodoHud?L("边角待办：开","Todo HUD: ON"):L("边角待办：关","Todo HUD: OFF"),()=>{
                bool prior=config.ShowTodoHud;
                try{
                    var save=typeof(ModConfig).Assembly.GetType("Terraria.ModLoader.Config.ConfigManager")!.GetMethod("Save",
                        BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,[typeof(ModConfig)],null)!;
                    config.ShowTodoHud=!prior;save.Invoke(null,[config]);notice=L("已更新","Saved");
                }catch(Exception){config.ShowTodoHud=prior;notice=L("未能保存边角待办设置。","Failed to save Todo HUD setting.");}
                rebuild=true;}));
        Text(L(
            "剧情防剧透按当前世界进度给建议，避免提前透露后续 Boss 与世界变化。击败月球领主后自动解除，也可手动关闭。",
            "Spoiler Guard tailors advice to your current world progression and avoids spoiling later bosses. Automatically unlocks after Moon Lord."));
        Buttons(
            (locked?L("已锁定 · 解锁编辑","Locked · Unlock Edit"):L("编辑中 · 锁定","Editing · Lock"),()=>{if(!locked)Leave();else{locked=false;rebuild=true;}}),
            (L("测试连接","Test Connection"),()=>{Commit();if(dirty.Count>0){notice=L("请先完成当前编辑。","Finish editing first.");return;}AdventureChat.Test(Settings);notice="";}),
            (L("从剪贴板导入","Import Clipboard"),ImportFromClipboard),
            (L("导出模板","Export JSON"),ExportToClipboard));
        Text(L(
            "支持一键从剪贴板导入 JSON、.env（如 OPENAI_API_KEY / ANTHROPIC_API_KEY / GEMINI_API_KEY）、端点 URL 或常见 API Key。",
            "One-click import from clipboard: JSON, .env lines (OPENAI_API_KEY, ANTHROPIC_API_KEY, GEMINI_API_KEY, etc.), endpoint URL, or raw API key."));
        Buttons(
            (s.FullDeepThinking?L("完整 AI · 深度思考：开","Full AI · Deep Thinking: ON"):L("完整 AI · 深度思考：关","Full AI · Deep Thinking: OFF"),()=>{Save(Settings with {FullDeepThinking=!Settings.FullDeepThinking});rebuild=true;}),
            (s.FullWebSearch?L("完整 AI · 联网搜索：开","Full AI · Web Search: ON"):L("完整 AI · 联网搜索：关","Full AI · Web Search: OFF"),()=>{Save(Settings with {FullWebSearch=!Settings.FullWebSearch});rebuild=true;}),
            (s.AutoTranslateWiki?L("自动实时翻译：开","Auto-Translate: ON"):L("自动实时翻译：关","Auto-Translate: OFF"),()=>{Save(Settings with {AutoTranslateWiki=!Settings.AutoTranslateWiki});rebuild=true;}));
        if(AdventureChat.Facade is {} facade)
        {
            var tr=facade.Translator;
            var batchRow=AdventureLayout.Row();
            batchButton=new AdventureButton("",()=>{
                if(tr.BatchRunning){tr.CancelBatch();return;}
                if(!Settings.AiEnabled){notice=L("请先启用 AI 并配置 API。","Enable AI and configure an API first.");return;}
                var candidates=facade.Cache.AllEntries().Concat(facade.Repository.GetAllSummaries());
                tr.StartBatch(candidates,Settings);
            });
            AdventureLayout.Place(batchRow,batchButton,0,1,202,28);
            batchProgress=AdventureLayout.Place(batchRow,new UIText("",0.72f),210,7,Math.Max(80,lastWidth-272),22);
            list.Add(batchRow);
            RefreshBatch(tr);
        }
        if(AiVisitPlayer.Current is {} visits)
        {
            Buttons((visits.Choice==VisitChoice.Enabled?L("完整助手使用限制：开","Full AI Limit: ON"):L("完整助手使用限制：关","Full AI Limit: OFF"),()=>{
                visits.Choose(visits.Choice!=VisitChoice.Enabled,AiVisitPlayer.Now);rebuild=true;}));
            Text(L(
                "限制随角色保存。窗口从首次打开计时，未关闭百科可持续使用；快速 AI 随时可用。解锁编辑可调整以下数值。",
                "Limits are saved per character. Quick AI is always available. Unlock edit to adjust values below."));
            Field("visitPeriod",L("周期（分钟）","Period (min)"),visits.Period.ToString());
            Field("visitCount",L("每周期次数","Calls / Period"),visits.Allowance.ToString());
            Field("visitWindow",L("重进窗口（分）","Window (min)"),visits.Window.ToString());
        }
        Text(L($"当前供应商：{s.ProviderPreset}（解锁编辑可切换 16 种预设）",$"Provider: {s.ProviderPreset} (Unlock edit to pick from 16 presets)"));
        if(!locked)
        {
            Buttons(AiPlannerPresets.All.Select(p=>((string.Equals(s.ProviderPreset,p.Id,StringComparison.OrdinalIgnoreCase)?"✓ ":"")+p.DisplayName,(Action)(()=>Preset(p.Id)))).ToArray());
        }
        Field("endpoint",L("API 端点","API Endpoint"),s.EndpointUrl);
        Field("model",L("模型","Model"),s.Model);
        Field("key","API Key",s.ApiKey,true);
        if(!locked)Buttons((L("清空 Key","Clear Key"),()=>{Save(Settings with {ApiKey=""},true);dirty.Remove("key");fields["key"].SetText("",false);}));
        Field("context",L("上下文 12–100","Context 12-100"),s.ContextWindowMessages.ToString());
        Field("output",L("输出 1024–16384","Max Tokens"),s.MaxOutputTokens.ToString());
        Text(L("向导角色预设","Guide Personas"));
        var personas=AdventureChat.Facade!.AiPlanner.GetAllPersonas();
        Buttons(personas.Select(p=>((s.ActivePersonaId==p.Id?"✓ ":"")+p.Name,(Action)(()=>{
            Commit();Save(Settings with {ActivePersonaId=p.Id});editingPersona=!p.IsBuiltIn?p.Id:null;rebuild=true;}))).ToArray());
        if(personas.FirstOrDefault(p=>p.Id==s.ActivePersonaId) is {Description.Length:>0} activeP)
            Text($"{activeP.Name}: {activeP.Description}");
        if(!locked)
        {
            Buttons((L("＋自定义角色","+ Custom Persona"),()=>{var p=new AiPersonaPreset(Guid.NewGuid().ToString("N"),L("新向导","New Guide"),"","");
                AdventureChat.Facade!.AiPlanner.UpsertCustomPersona(p);AdventureChat.ReloadSettings();
                Save(Settings with {ActivePersonaId=p.Id});editingPersona=p.Id;rebuild=true;}));
            var edit=personas.FirstOrDefault(p=>!p.IsBuiltIn && p.Id==(editingPersona??s.ActivePersonaId));
            if(edit!=null){editingPersona=edit.Id;
                Field("name",L("名称","Name"),edit.Name);
                Field("description",L("简介","Description"),edit.Description);
                Field("prompt",L("角色提示词","System Prompt"),edit.Prompt);
                Buttons((L("删除此角色","Delete Persona"),()=>{
                    AdventureChat.Facade!.AiPlanner.DeleteCustomPersona(edit.Id);AdventureChat.ReloadSettings();editingPersona=null;dirty.Clear();rebuild=true;}));}
        }
        Recalculate();list.Recalculate();
    }
    private void RefreshBatch(WikiTranslationService translator)
    {
        if(batchButton==null || batchProgress==null)return;
        batchButton.Label=translator.BatchRunning?L("停止批量翻译","Stop Batch Translate"):L("一键翻译外文词条","Batch Translate Foreign Entries");
        if(batchProgress.Text!=translator.BatchStatus)batchProgress.SetText(translator.BatchStatus);
    }
    public override void Update(GameTime time)
    {
        if(AdventureChat.Facade is {} facade)RefreshBatch(facade.Translator);
        int w=(int)GetDimensions().Width;
        if(w>100 && (w!=lastWidth || rebuild)){Commit();rebuild=false;lastWidth=w;Build();}
        base.Update(time);
        bool focus=Focused;
        if(!locked && wasFocused && !focus){Leave();}
        else if(!locked && DateTimeOffset.UtcNow-editTime>TimeSpan.FromMilliseconds(550))Commit();
        wasFocused=focus;
    }
    protected override void DrawSelf(SpriteBatch sb)
    {
        var b=GetDimensions().ToRectangle();VanillaWikiTheme.DrawVanillaBox(sb,b,VanillaWikiTheme.WindowBg,VanillaWikiTheme.WindowBorder);
        VanillaWikiTheme.DrawBorderedText(sb,notice.Length>0?notice:AdventureChat.Notice,new Vector2(b.X+12,b.Bottom-24),VanillaWikiTheme.TextSecondary,0.72f);
    }
}
