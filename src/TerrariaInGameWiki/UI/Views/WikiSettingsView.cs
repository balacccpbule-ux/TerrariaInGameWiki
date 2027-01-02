using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.OS;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiSettingsView:UIElement
{
    private enum Section { General, Connection, Persona, Limits, Translation, Library, Buttons, Diagnostics }
    private Section section;
    private readonly List<AdventureButton> tabs=[];
    // UIList's default sort can reorder rows whose CompareTo returns zero.
    private readonly UIList list=new(){ListPadding=6,ManualSortMethod=static _=>{}};
    private readonly UIScrollbar scroll=new();
    private readonly Dictionary<string,VanillaSearchInput> fields=[];
    private readonly HashSet<string> dirty=[];
    private bool locked=true,rebuild=true;
    private string? editingPersona;
    private DateTimeOffset editTime;
    private int lastWidth;
    private string notice="";
    private AdventureButton? batchButton;
    private UIText? batchProgress,newModProgress;
    internal bool Focused=>fields.Values.Any(f=>f.Focused);
    private AiPlannerSettings Settings=>AdventureChat.Settings;
    private static string L(string zh,string en)=>WikiUi.T(zh,en);

    private readonly Action<bool> navigateGroup;
    private static bool IsMore(Section page)=>page is Section.Translation or Section.Library or Section.Diagnostics;
    internal WikiSettingsView(Action<bool> navigateGroup)
    {
        this.navigateGroup=navigateGroup;
        foreach(var page in Enum.GetValues<Section>())
        {
            var tab=new AdventureButton("",()=>Select(page));
            tab.Top.Set(10,0);tab.Height.Set(34,0);Append(tab);tabs.Add(tab);
        }
        list.Width.Set(-43,1);list.Height.Set(-84,1);list.Top.Set(54,0);list.Left.Set(13,0);
        scroll.Left.Set(-24,1);scroll.Height.Set(-84,1);scroll.Top.Set(54,0);
        Append(list);Append(scroll);list.SetScrollbar(scroll);
    }
    internal void Leave()
    {
        Commit();
        foreach(var f in fields.Values)f.Blur();
        choosingPalette=false;locked=true;dirty.Clear();editingPersona=null;rebuild=true;staged=null;chooseProvider=false;
    }
    internal void Open(bool more=false){choosingLanguage=confirmTranslation=false;section=more?Section.Translation:Section.General;scroll.ViewPosition=0;locked=true;rebuild=true;notice="";}
    internal void OpenConnection() => Select(Section.Connection);
    internal void OpenButtons() => Select(Section.Buttons);
    internal void OpenAppearance()
    {
        Select(Section.General);
        choosingPalette=true;
        scroll.ViewPosition=0;
        rebuild=true;
    }
    private void Select(Section page)
    {
        // More and Config share this view. Route cross-group shortcuts through the top bar too.
        if(IsMore(page)!=IsMore(section))navigateGroup(IsMore(page));
        if(page==section)return;
        Leave();section=page;notice="";scroll.ViewPosition=0;
    }
    private (string,Action) EditButton()=>(
        locked?L("解锁编辑","Unlock editing"):L("完成编辑","Done"),
        ()=>{if(!locked)Leave();else{locked=false;rebuild=true;notice="";}});

    private void Save(AiPlannerSettings s,bool clear=false)
    {
        tested=null;AdventureChat.Save(s,clear);notice=L("已更新","Saved");
    }
    private void Field(string key,string label,string value,bool secret=false)
    {
        var row=AdventureLayout.Row();
        AdventureLayout.Place(row,new UIText(label,0.74f),2,7,118,24);
        var box=Input(key,label,value,secret);
        float clearWidth=secret && !locked?Math.Max(80,VanillaWikiTheme.MeasureText(L("清空 Key","Clear Key"),0.72f).X+22):0;
        AdventureLayout.Place(row,box,120,0,Math.Max(90,lastWidth-172-(clearWidth>0?clearWidth+6:0)),30);
        if(clearWidth>0)AdventureLayout.Button(row,lastWidth-52-clearWidth,clearWidth,L("清空 Key","Clear Key"),
            ()=>{Save(Settings with {ApiKey=""},true);dirty.Remove("key");box.SetText("",false);});
        list.Add(row);
    }
    private VanillaSearchInput Input(string key,string label,string value,bool secret=false)
    {
        var box=new VanillaSearchInput{Placeholder=label,MaskText=secret,ReadOnly=locked};
        box.SetText(value,false);fields[key]=box;
        box.OnTextChanged+=_=>{dirty.Add(key);editTime=DateTimeOffset.UtcNow;};
        box.OnSubmitted+=_=>{
            Commit();
            if(dirty.Count!=0)return;
            if(section==Section.General)box.Blur();
            else Leave();
        };
        return box;
    }
    private void OpenRequestSettings()
    {
        Commit();
        if(dirty.Count!=0)return;
        Select(Section.General);
        locked=false;rebuild=true;scroll.ViewPosition=0;
    }

    // The only editable group on General. Unlike a connection, it owns no credentials.
    private void RequestSettings(AiPlannerSettings s)
    {
        string hint=locked
            ? WikiUi.Format("请求超时 {0} 秒    历史消息 {1} 条    最大输出 {2} tokens",
                "Timeout {0}s    History {1} messages    Max output {2} tokens",s.TimeoutSeconds,s.ContextWindowMessages,s.MaxOutputTokens)
            : L("所有模型共用，切换或导入连接时保留。","Shared by all models. Switching or importing connections keeps these values.");
        Foldout(L("AI 通用参数","AI request settings"),hint,!locked,()=>{
            if(locked)OpenRequestSettings();
            else Leave();
        });
        if(locked)return;

        var controls=new[]{
            ("timeout",L("请求超时（秒）","Timeout (s)"),s.TimeoutSeconds,"10–180"),
            ("context",L("历史消息","History (messages)"),s.ContextWindowMessages,"12–100"),
            ("output",L("最大输出（tokens）","Max Tokens"),s.MaxOutputTokens,"1024–16384")
        };
        int width=lastWidth-52;
        float minimum=controls.Max(c=>VanillaWikiTheme.MeasureText(c.Item2,0.76f).X+
            VanillaWikiTheme.MeasureText(c.Item4,0.68f).X+28);
        int cols=width>=Math.Max(705,minimum*3+28)?3:1;
        for(int i=0;i<controls.Length;i+=cols)
        {
            var row=AdventureLayout.Row(55);
            for(int j=0;j<cols;j++)
            {
                var (key,label,value,range)=controls[i+j];
                float x=j*(width+14f)/cols,w=(width+14f)/cols-14;
                var caption=new UIText(label,0.76f){TextColor=VanillaWikiTheme.TextSecondary};
                float size=VanillaWikiTheme.MeasureText(range,0.68f).X;
                AdventureLayout.Place(row,caption,x+2,1,w-size-14,22);
                AdventureLayout.Place(row,new UIText(range,0.68f){TextColor=Color.LightSteelBlue},x+w-size-6,3,size+4,21);
                AdventureLayout.Place(row,Input(key,label,value.ToString()),x,23,w,30);
            }
            list.Add(row);
        }
        {
            var row=AdventureLayout.Row();
            var profiles=new[]{(AiRequestProfile.Local,L("本地均衡","Local balanced")),
                (AiRequestProfile.LowVram,L("低显存","Low VRAM")),
                (AiRequestProfile.Default,L("恢复请求默认值","Reset request settings"))};
            float stride=(width+8)/3f;
            foreach(var (profile,label) in profiles)
            {
                var button=new AdventureButton(label,()=>Tune(profile));
                if(profile!=AiRequestProfile.Default)profileButtons.Add((profile,button));
                AdventureLayout.Place(row,button,row.Children.Count()*stride,1,stride-8,28);
            }
            list.Add(row);
        }
        MarkProfile(s);
        Text(L("本地模型回复慢时，可试用「本地均衡」。显存紧张时选「低显存」。","Try Local balanced for slow local replies or Low VRAM when GPU memory is limited."));
    }
    private readonly List<(AiRequestProfile Profile,AdventureButton Button)> profileButtons=[];
    private void MarkProfile(AiPlannerSettings s)
    {
        foreach(var (profile,button) in profileButtons)
        {
            var target=s.Tune(profile);
            button.Selected=s.TimeoutSeconds==target.TimeoutSeconds && s.MaxOutputTokens==target.MaxOutputTokens &&
                s.ContextWindowMessages==target.ContextWindowMessages;
        }
    }
    private void Tune(AiRequestProfile profile)
    {
        if(locked)return;
        dirty.ExceptWith(new[]{"timeout","context","output"});
        Commit();
        if(dirty.Count!=0){notice=L("请先完成当前编辑。","Finish editing first.");return;}
        Save(Settings.Tune(profile));
        rebuild=true;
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
        foreach(var k in dirty.OrderBy(key=>key=="endpoint"?0:1).ToArray())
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
                    s=s.WithEndpoint(matched?.Id??"Custom",norm);
                    break;
                case "model" when v.Length>0:s=s with {Model=v};break;
                case "key" when v.Length>0 && !dirty.Contains("endpoint"):s=s with {ApiKey=v};break;
                case "timeout":
                    if(!int.TryParse(v,out int seconds) || seconds is <AiPlannerSettings.MinTimeout or >AiPlannerSettings.MaxTimeout)
                    {notice=L("超时须为 10–180 秒。","Enter a timeout of 10–180 seconds.");continue;}
                    s=s with {TimeoutSeconds=seconds};break;
                case "context" when int.TryParse(v,out int c) && c is >=12 and <=100:s=s with {ContextWindowMessages=c};break;
                case "output" when int.TryParse(v,out int n) && n is >=1024 and <=16384:s=s with {MaxOutputTokens=n};break;
                case "name":case "description":case "prompt":continue;
                default:notice=L("编辑中的值尚未生效","Value not yet valid");continue;
            }
            dirty.Remove(k);change=true;
        }
        if(change)
        {
            Save(s);MarkProfile(s);
            if(!dirty.Contains("key") && fields.TryGetValue("key",out var keyBox))keyBox.SetText(Settings.ApiKey,false);
            if(!dirty.Contains("endpoint") && fields.TryGetValue("endpoint",out var endpointBox))endpointBox.SetText(Settings.EndpointUrl,false);
        }
        if(editingPersona!=null && dirty.Overlaps(new[]{"name","description","prompt"}) && Value("name").Length>0)
        {
            AdventureChat.Facade!.AiPlanner.UpsertCustomPersona(new(editingPersona,Value("name"),Value("description"),Value("prompt")));
            AdventureChat.ReloadSettings();dirty.ExceptWith(new[]{"name","description","prompt"});notice=L("角色已更新","Persona updated");
        }
    }
    private AiPlannerSettings? staged,tested;
    private bool chooseProvider;
    private string displayedProvider="";
    private void Preset(string name)
    {
        Commit();
        if(dirty.Count>0){notice=L("请先完成编辑。","Finish editing first.");return;}
        var p=AiPlannerPresets.GetPreset(name);
        if(p.EndpointUrl.Length==0){
            chooseProvider=false;locked=false;rebuild=true;
            notice=L("先填写自定义 API 端点，再填写模型和密钥。","Enter the custom API endpoint first, then the model and key.");
            return;
        }
        if(Settings.EndpointUrl==p.EndpointUrl && Settings.ProviderPreset==p.ProviderPreset){
            chooseProvider=false;locked=false;rebuild=true;return;
        }
        staged=Settings.WithEndpoint(p.ProviderPreset,p.EndpointUrl) with {Model=p.Model,ApiKey="",AiEnabled=false};
        notice="";rebuild=true;scroll.ViewPosition=0;
    }
    private void ImportFromClipboard()
    {
        try
        {
            if(dirty.Count>0){notice=L("请先完成编辑。","Finish editing first.");return;}
            string clip=Platform.Get<IClipboard>().Value??"";
            var kind=ImportHints.Detect(clip);
            if(clip.Length>64000||kind is PasteKind.Guide or PasteKind.Library or PasteKind.Terms){
                notice=ImportHints.Tip(kind);return;
            }
            if(AiProviderImporter.TryImport(clip,Settings,out var updated,out string summary))
            {
                var destination=new Uri(updated.EndpointUrl);
                if(destination.Query!=""||CommunityReader.Secret.IsMatch(updated.Model+" "+updated.ProviderPreset+" "+updated.EndpointUrl)
                    ||updated.Model.Length>160||updated.Model.Any(char.IsControl)
                    ||(updated.ApiKey.Length>0&&(updated.Model.Contains(updated.ApiKey)||updated.EndpointUrl.Contains(updated.ApiKey)))){
                    notice=L("请将密钥单独填入 Key 栏，核对模型和端点。","Use the key field. Check the model and endpoint.");return;
                }
                staged=updated with {AiEnabled=false};
                chooseProvider=false;notice="";rebuild=true;scroll.ViewPosition=0;
            }
            else notice=kind==PasteKind.Plain?ImportHints.Tip(kind):summary;
        }
        catch(Exception){notice=L("请检查连接配置的格式。","Check your provider settings.");}
    }
    private void PreviewConnection(AiPlannerSettings next){
        var preset=AiPlannerPresets.Find(next.ProviderPreset);
        Accent(L("确认连接配置","Review connection"));
        Text(L("目标服务    ","Destination    ")+(preset?.DisplayName??"Custom")+"    "+new Uri(next.EndpointUrl).GetLeftPart(UriPartial.Authority));
        Text(L("模型    ","Model    ")+next.Model+"     /     "+(next.ApiKey.Length==0?L("未提供密钥","No key supplied"):next.ApiKey==Settings.ApiKey?L("保留密钥","Keep key"):L("更新密钥","Replace key")));
        Accent(L("请确认密钥所属的服务地址。通用 sk- 密钥沿用当前地址。确认后 AI 暂停，测试连接后可启用。","Check the host. Generic sk- keys use your current endpoint. Saving pauses AI until you enable it."),"#FFCA95");
        Buttons((L("确认保存","Confirm settings"),()=>{
            Save(Settings.WithEndpoint(next.ProviderPreset,next.EndpointUrl) with {
                Model=next.Model,ApiKey=next.ApiKey,ApiKeyOrigin=next.ApiKeyOrigin,AiEnabled=false
            });
            staged=null;locked=false;chooseProvider=false;rebuild=true;
            notice=L("已保存。核对模型和密钥后测试连接。","Saved. Check model and key, then test.");}),
            (L("取消","Cancel"),()=>{staged=null;rebuild=true;notice=L("已取消，原配置未变。","Cancelled. Settings unchanged.");}));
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
        foreach(var f in fields.Values)f.Blur();
        newModProgress=null;
        fields.Clear();profileButtons.Clear();dirty.Clear();batchButton=null;batchProgress=null;
        float position=scroll.ViewPosition;
        list.Clear();
        bool more=IsMore(section);
        float stride=(lastWidth-20f)/Enum.GetValues<Section>().Count(p=>IsMore(p)==more);
        int column=0;
        for(int i=0;i<tabs.Count;i++)
        {
            if(IsMore((Section)i)!=more)
            {
                if(tabs[i].Parent!=null)tabs[i].Remove();
                continue;
            }
            if(tabs[i].Parent==null)Append(tabs[i]);
            tabs[i].Label=(Section)i switch {
                Section.General=>L("通用","General"),
                Section.Connection=>L("AI 连接","AI connection"),
                Section.Persona=>L("AI 人设","AI personas"),
                Section.Limits=>L("使用限制","Usage limits"),
                Section.Library=>L("资料库","Library"),
                Section.Buttons=>L("按钮","Buttons"),
                Section.Diagnostics=>L("运行诊断","Diagnostics"),
                _=>L("词条翻译","Translation")
            };
            tabs[i].Left.Set(13+column++*stride,0);
            tabs[i].Width.Set(stride-6,0);
            tabs[i].Selected=i==(int)section;
        }
        switch(section)
        {
            case Section.General: General(Settings);break;
            case Section.Connection: Connection(Settings);break;
            case Section.Persona: Personas(Settings);break;
            case Section.Limits: Limits();break;
            case Section.Translation: Translation(Settings);break;
            case Section.Library: LibraryPage();break;
            case Section.Diagnostics: DiagnosticsPage();break;
            case Section.Buttons: ButtonSettings();break;
        }
        Recalculate();list.Recalculate();scroll.ViewPosition=position;
    }

    private void AddOption(OptionRow row)
    {
        row.Width.Set(0,1);row.Height.Set(57,0);list.Add(row);
    }

    private void Option(string title,string hint,bool? enabled,Action run,string action="") =>
        AddOption(new OptionRow(title,hint,enabled,()=>{run();rebuild=true;},action));

    private void Foldout(string title,string hint,bool expanded,Action toggle,string? expand=null)
    {
        AddOption(new OptionRow(title,hint,null,()=>{
            Commit();
            if(dirty.Count!=0)return; // Keep invalid input visible for correction.
            toggle();rebuild=true;
        },expanded?L("收起","Collapse"):expand??L("展开","Expand")));
    }

    private sealed class OptionRow(string title,string hint,bool? enabled,Action run,string action):UIElement
    {
        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            if(AdventureLayout.ContainsVisible(this,evt.MousePosition.ToPoint()))run();
        }
        protected override void DrawSelf(SpriteBatch sb)
        {
            var b=GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(sb,b,IsMouseHovering?VanillaWikiTheme.CardHover:VanillaWikiTheme.CardAltBg,
                IsMouseHovering?VanillaWikiTheme.LinkColor:VanillaWikiTheme.WindowBorder);
            float titleScale=Math.Min(0.82f,(b.Width-158)/Math.Max(1f,VanillaWikiTheme.MeasureText(title,1).X));
            VanillaWikiTheme.DrawBorderedText(sb,title,new(b.X+14,b.Y+6),VanillaWikiTheme.TextPrimary,titleScale);
            float scale=Math.Min(0.7f,(b.Width-158)/Math.Max(1f,VanillaWikiTheme.MeasureText(hint,1).X));
            VanillaWikiTheme.DrawBorderedText(sb,hint,new(b.X+14,b.Y+30),VanillaWikiTheme.TextSecondary,scale);
            if(enabled is not bool on)
            {
                var button=new Rectangle(b.Right-122,b.Y+12,108,32);
                VanillaWikiTheme.DrawVanillaBox(sb,button,VanillaWikiTheme.ButtonHover,VanillaWikiTheme.WindowBorder);
                VanillaWikiTheme.DrawCenteredButtonText(sb,action,button,VanillaWikiTheme.AccentGold);
                return;
            }
            var track=new Rectangle(b.Right-64,b.Y+16,50,25);
            var label=new Rectangle(b.Right-121,b.Y+11,52,34);
            var tint=on?new Color(143,245,199):VanillaWikiTheme.TextMuted;
            VanillaWikiTheme.DrawCenteredButtonText(sb,on?L("开启","On"):L("关闭","Off"),label,tint);
            VanillaWikiTheme.DrawVanillaBox(sb,track,on?new Color(32,123,112):VanillaWikiTheme.InputBg,VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawVanillaBox(sb,new Rectangle(track.X+(on?28:4),track.Y+4,18,17),tint,VanillaWikiTheme.WindowBorder);
        }
    }

    private bool choosingLanguage,confirmTranslation;
    private int shownRevision=-1,shownCount=-1;
    private bool shownBusy;
    private void LanguageControls(AiPlannerSettings s)
    {
        bool busy=UiLanguageSession.Busy;
        int count=UiLanguageSession.Count,total=UiLanguageSession.Total;
        string auto=L("跟随游戏","Follow game");
        string name=UiLanguageSession.Name;
        Option(L("界面语言","UI language")+"  ·  "+name,
            L("切换后重新打开百科即可生效。只改变界面，不改变词条或游戏语言。","Reopen the wiki to refresh all controls. Article and game languages stay unchanged."),
            null,()=>{choosingLanguage=!choosingLanguage;confirmTranslation=false;},choosingLanguage?L("收起","Collapse"):L("切换语言","Language"));
        if(busy)
        {
            Buttons((L("停止翻译","Stop translation")+$"  {count}/{total}",UiLanguageSession.Cancel));
            return;
        }
        if(!choosingLanguage)return;
        (string,Action) Choice(string id,string title)=>
            ((UiLanguageSession.Preference==id?"✓ ":"")+title,()=>{
                if(!UiLanguageSession.Select(id)){notice=L("无法保存语言。","Could not save language.");return;}
                notice=L("重新打开百科以刷新全部界面。","Reopen the wiki to refresh all controls.");
                confirmTranslation=false;rebuild=true;
            });
        Buttons(WikiUi.Native.Select(x=>Choice(x.Code,x.Name)).Prepend(Choice("auto",auto)).ToArray());
        Text(L("更多语言 · 使用你配置的 AI 补译，缺失项保留英文或原文。","More languages · Translate with your own AI. Missing labels use English or the original text."));
        Buttons(WikiUi.Additional.Select(x=>Choice(x.Code,x.Name)).ToArray());
        if(total==0){Text(L("该语言已内置，无需调用 AI。","Built in. No AI required."));return;}
        Text(L("AI 界面翻译","AI UI translation")+"  ·  "+name+$"  {count}/{total}");
        if(WikiUi.Language=="en")Text("English controls are built in. AI can translate the remaining preset gear tips from Chinese.");
        if(count==total)return;
        if(UiLanguageSession.Interrupted)Text(L("翻译未完成。已保存可用译文，下次从缺失项继续。","Stopped early. Saved translations will be skipped on retry."));
        if(!s.AiEnabled || !AiPlannerService.IsConfigured(s))
        {
            Buttons((L("配置 AI","Set up AI"),OpenConnection));
            return;
        }
        if(!confirmTranslation)
            Buttons((L("用 AI 补译界面","Translate UI with AI"),()=>{confirmTranslation=true;rebuild=true;}));
        else
        {
            Text(L("仅发送内置界面文案和配装提示至当前 AI 服务。可能产生费用。结果仅保存到本机。","Only built-in UI labels and gear tips go to your AI provider. Charges may apply. Results stay on this device."));
            Text(s.Model+"  ·  "+L("预计请求批次","Estimated requests")+" "+((total-count+23)/24));
            Buttons((L("开始翻译","Start translation"),()=>{
                confirmTranslation=false;
                if(AdventureChat.Facade?.AiPlanner is AiPlannerService service)UiLanguageSession.Begin(service,Settings);
                rebuild=true;
            }),(L("取消","Cancel"),()=>{confirmTranslation=false;rebuild=true;}));
        }
    }

    internal static string ToggleTaskHud()
    {
        var config=ModContent.GetInstance<WikiClientConfig>();
        var pending=(WikiClientConfig)ConfigManager.GeneratePopulatedClone(config);
        pending.ShowTodoHud=!config.ShowTodoHud;
        try
        {
            if(config.SaveChanges(pending)==ConfigSaveResult.Success)
                return pending.ShowTodoHud?L("关闭百科后显示置顶任务。","Close the wiki to see pinned tasks."):
                    L("已隐藏边角待办。","Task HUD hidden.");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        return L("未能保存待办设置。","Could not save HUD settings.");
    }

    private void OpacitySettings(WikiClientConfig config)
    {
        void Adjust(bool canvas,int next)
        {
            var pending=(WikiClientConfig)ConfigManager.GeneratePopulatedClone(ModContent.GetInstance<WikiClientConfig>());
            if(canvas)pending.PlannerBackgroundOpacity=Math.Clamp(next,0,100);
            else pending.WikiBackgroundOpacity=Math.Clamp(next,0,100);
            try{notice=config.SaveChanges(pending)==ConfigSaveResult.Success?"":L("未能保存透明度","Could not save opacity");}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){notice=L("未能保存透明度","Could not save opacity");}
            rebuild=true;
        }
        bool pair=lastWidth>=940;
        var row=AdventureLayout.Row(72);
        float width=pair?(lastWidth-50f)/2:lastWidth-44;
        void Opacity(bool canvas,string title,int value)
        {
            var card=AdventureLayout.Place(row,new OpacityCard(title,value),canvas && pair?width+6:0,0,width,72);
            var choices=new (string Label,int Next)[]{(L("透明","Transparent"),0),("−10%",value-10),
                ("50%",50),("+10%",value+10),(L("不透明","Opaque"),100)};
            float stride=(width-20)/choices.Length;
            for(int i=0;i<choices.Length;i++)
            {
                var (label,next)=choices[i];
                var button=new AdventureButton(label,()=>Adjust(canvas,next)){
                    Selected=value==next,Disabled=(value==0 && next<0) || (value==100 && next>100)
                };
                AdventureLayout.Place(card,button,12+i*stride,34,stride-4,29);
            }
        }
        Opacity(false,L("百科界面 · 背景不透明度","Wiki background opacity"),config.WikiBackgroundOpacity);
        if(!pair){list.Add(row);row=AdventureLayout.Row(72);}
        Opacity(true,L("规划板 · 画布不透明度","Planner canvas opacity"),config.PlannerBackgroundOpacity);
        list.Add(row);
    }

    private sealed class OpacityCard(string title,int value):UIElement
    {
        protected override void DrawSelf(SpriteBatch sb)
        {
            var b=GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(sb,b,VanillaWikiTheme.CardAltBg,VanillaWikiTheme.WindowBorder);
            var scale=Math.Min(.8f,(b.Width-88)/Math.Max(1,VanillaWikiTheme.MeasureText(title,1).X));
            VanillaWikiTheme.DrawBorderedText(sb,title,new(b.X+14,b.Y+6),VanillaWikiTheme.TextPrimary,scale);
            WikiChrome.Label(sb,$"{value}%",new(b.Right-73,b.Y+3,62,25),WikiChrome.Gold,.8f);
        }
    }

    private void General(AiPlannerSettings s)
    {
        LiteSwitch();
        PaletteSettings();
        var config=ModContent.GetInstance<WikiClientConfig>();
        OpacitySettings(config);
#if WIKI_LOCAL_COMPANION
        if(OperatingSystem.IsWindows())CompanionSettings();
#endif
        RequestSettings(s);
        LanguageControls(s);
        string wiki=WikiKeybinds.Label(nameof(WikiKeybinds.ToggleWiki)),quick=WikiKeybinds.Label(nameof(WikiKeybinds.QuickSearch)),
            inspect=WikiKeybinds.Label(nameof(WikiKeybinds.InspectUnderCursor));
        Text(L("Afires 游戏内百科 · 工坊 3855070249    按键打开浏览器时，请核对模组名称与绑定键。","Afires In-Game Wiki · Workshop 3855070249    Browser opened? Check your installed mod and bindings."));
        if(!WikiButtonsUI.Has(WikiButton.Notes))Buttons((L("仅开启攻略分享","Enable Guides"),()=>ChangeButton(WikiButton.Notes)));
        if(!WikiButtonsUI.Has(WikiButton.FieldGuide))Buttons((L("仅开启随身手册","Enable Field guide"),()=>ChangeButton(WikiButton.FieldGuide)));
        Option(L("百科快捷键","Key bindings"),"["+wiki+"] "+L("打开百科","Open wiki")+"     ["+quick+"] "+L("便携速查","Quick search")+"     ["+inspect+"] "+L("光标查词","Inspect"),null,()=>ModContent.GetInstance<WikiUISystem>().OpenHotkeyConfig(),L("修改键位","Edit keys"));
        if(ModLoader.HasMod(ConversionTableBridge.ModName))
            Option(L("转化桌兑换估算","Conversion estimates"),L("实物计入库存。可兑换数量单列，不自动花费能量。","Stored items count as stock. Estimates never spend energy."),config.ShowConversionQuotes,()=>{
                var next=(WikiClientConfig)ConfigManager.GeneratePopulatedClone(config);
                next.ShowConversionQuotes=!config.ShowConversionQuotes;
                notice=config.SaveChanges(next)==ConfigSaveResult.Success?"":L("保存失败","Could not save");
            });
        Option(L("边角待办","Pinned tasks"),L("在屏幕边角显示置顶任务和材料持有量。","Show pinned tasks and material counts while playing."),
            config.ShowTodoHud,()=>notice=ToggleTaskHud());
        Option(L("AI 助手","AI guide"),L("启用完整助手和快速问答。服务商和密钥可在「AI 连接」中设置。","Enable full and quick AI. Set your provider and key in AI connection."),
            s.AiEnabled,()=>Save(Settings with {AiEnabled=!s.AiEnabled}));
        if(s.AiEnabled)
            Option(L("AI 仅给建议","Advice only"),L("新提问不会自动改动画板、待办或切换页面。","New questions won’t change plans, tasks or pages automatically."),
                s.AdviceOnly,()=>Save(Settings with {AdviceOnly=!s.AdviceOnly}));
        Option(L("剧情防剧透","Spoiler guard"),L("按当前进度给出建议，击败月球领主后自动解除。","Keep advice within your current progression until Moon Lord falls."),
            s.StoryPlayMode,()=>Save(Settings with {StoryPlayMode=!s.StoryPlayMode}));
        Option(L("深度思考","Deep thinking"),L("让完整助手用更多时间分析复杂问题。","Give the full guide more time to reason through complex questions."),
            s.FullDeepThinking,()=>Save(Settings with {FullDeepThinking=!s.FullDeepThinking}));
        Option(L("联网搜索","Web search"),L("允许完整助手联网查找补充资料。","Allow the full guide to search the web for additional information."),
            s.FullWebSearch,()=>Save(Settings with {FullWebSearch=!s.FullWebSearch}));
    }

    private void Connection(AiPlannerSettings s)
    {
        if(staged is {} preview){PreviewConnection(preview);return;}
        Accent(L("选择服务商   →   填模型和密钥   →   测试连接   →   启用 AI","Choose provider   →   Model and key   →   Test   →   Enable"));
        displayedProvider=s.ProviderPreset;
        var current=AiPlannerPresets.Find(s.ProviderPreset);
        string name=current is { EndpointUrl.Length: > 0 }?current.DisplayName:L("自定义","Custom");
        Foldout(L("服务商","Provider")+"  ·  "+name,
            L("可选云端服务、本地模型或自定义 API 地址。","Choose a cloud provider, a local model or your own API endpoint."),
            chooseProvider,()=>chooseProvider=!chooseProvider,L("选择服务商","Choose provider"));
        if(chooseProvider)
        {
            var builtIn=AiPlannerPresets.All.Where(p=>p.EndpointUrl.Length>0)
                .ToLookup(p=>AiProviderImporter.IsLoopback(new Uri(p.EndpointUrl)));
            void Group(string heading,IEnumerable<AiProviderPreset> providers)
            {
                Accent(heading);
                int columns=Math.Clamp((lastWidth-44)/144,1,7);
                float stride=Math.Min(185,(lastWidth-44f)/columns);
                foreach(var line in providers.Chunk(columns))
                {
                    var row=AdventureLayout.Row(34);
                    foreach(var p in line)
                    {
                        var button=new AdventureButton(p.DisplayName,()=>Preset(p.Id)){Selected=p==current};
                        AdventureLayout.Place(row,button,row.Children.Count()*stride,0,stride-7,33);
                    }
                    list.Add(row);
                }
            }
            Group(L("云端服务","Cloud services"),builtIn[false]);
            Group(L("本地服务","Local services"),builtIn[true]);
            Buttons((L("自定义 API 地址","Custom API endpoint"),()=>Preset("Custom")));
            return;
        }
        if(tested==s)Buttons((L("启用并提问","Enable and ask"),()=>{Save(s with {AiEnabled=true});Question?.Invoke(L("接下来做什么？","What should I do next?"));}));
        Option(L("AI 助手","AI guide"),L("保存配置后启用。联网提问使用你自己的服务。","Enable after setup. Online requests use your own provider."),
            s.AiEnabled,()=>Save(Settings with {AiEnabled=!s.AiEnabled}));
        Buttons(EditButton(),
            (L("测试连接","Test connection"),()=>{Commit();if(dirty.Count>0){notice=L("请先完成当前编辑。","Finish editing first.");return;}var probe=Settings;tested=null;AdventureChat.Test(probe,ok=>{if(section==Section.Connection&&dirty.Count==0&&probe==Settings){tested=ok?probe:null;if(ok)WikiUISystem.TestedConnection();rebuild=true;}});notice="";}),
            (L("导入连接配置","Import connection"),ImportFromClipboard),
            (L("导出模板","Export template"),ExportToClipboard));
        if(s.IsLocal)
            Text(L("请先启动本地 API 服务，填写已加载模型的标识符。完整 AI 需要为工具和对话预留上下文。",
                "Start the local API server and enter the loaded model ID. Leave context space for tools and chat."));
        else Text(L($"当前服务商为 {s.ProviderPreset}。可导入 JSON、.env、端点或密钥，导出模板不含密钥。",
            $"Using {s.ProviderPreset}. Import JSON, .env, a URL or a key. Exported templates omit keys."));
        Field("endpoint",L("API 端点","API Endpoint"),s.EndpointUrl);
        Field("model",L("模型","Model"),s.Model);
        Field("key","API Key",s.ApiKey,true);
        Buttons((L("前往通用参数","Open shared settings"),OpenRequestSettings));
    }

    private void Personas(AiPlannerSettings s)
    {
        Buttons(EditButton());
        var personas=AdventureChat.Facade!.AiPlanner.GetAllPersonas();
        foreach(var p in personas)
            Option(p.Name,p.Description.ReplaceLineEndings(" "),null,()=>{
                if(p.Id==Settings.ActivePersonaId)return;
                Commit();dirty.Clear();Save(Settings with {ActivePersonaId=p.Id});editingPersona=!p.IsBuiltIn?p.Id:null;
            },s.ActivePersonaId==p.Id?L("✓ 使用中","✓ Active"):L("选用","Select"));
        if(!locked)
        {
            Buttons((L("＋自定义角色","+ Custom Persona"),()=>{Commit();dirty.Clear();var p=new AiPersonaPreset(Guid.NewGuid().ToString("N"),L("新向导","New Guide"),"","");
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
    }

    private void Limits()
    {
        if(AiVisitPlayer.Current is not {} visits)return;
        Text(L("如果频繁询问 AI 打断了探索的节奏，不妨开启使用限制，给自己留些摸索的时间。",
            "If frequent AI checks interrupt your exploration, try a visit limit to leave room for discovery."));
        Option(L("限制完整助手的使用次数","Limit full AI visits"),
            L("限制随角色保存。快速 AI 始终可用。","Limits are per character. Quick AI remains available."),
            visits.Choice==VisitChoice.Enabled,()=>visits.Choose(visits.Choice!=VisitChoice.Enabled,AiVisitPlayer.Now));
        if(locked)Buttons(EditButton(),(L("调整请求超时","Adjust timeout"),OpenRequestSettings));
        else Buttons(EditButton(),(L("恢复使用限制默认值","Reset usage limits"),()=>{
            dirty.Clear();visits.ResetDefaults();rebuild=true;notice=L("使用限制已重置","Usage limits reset");
        }),(L("调整请求超时","Adjust timeout"),OpenRequestSettings));
        Field("visitPeriod",L("周期（分钟）","Period (min)"),visits.Period.ToString());
        Field("visitCount",L("每周期次数","Visits per period"),visits.Allowance.ToString());
        Field("visitWindow",L("重进窗口（分）","Reopen (min)"),visits.Window.ToString());
        Text(L("这里只限制打开次数。请求超时请在「通用」中调整。","These limits only count visits. Set the request timeout under General."));
        Text(L("从首次打开助手起计时。重进窗口内再次打开不扣次数，保持百科开启可继续使用。",
            "The timer starts on first use. Reopening within the grace period costs no visit. An open wiki stays usable."));
    }

    internal void RefreshTranslation(){if(section==Section.Translation)rebuild=true;}
    private void Translation(AiPlannerSettings s)
    {
        Option(L("翻译为","Translate to")+"  ·  "+WikiArticleLanguage.Label(WikiTranslationService.CurrentTargetLang),
            L("词条和新模组资料共用目标语言，界面语言单独设置。","Entries and new mods share this language. Menus are independent."),
            null,WikiUISystem.EditArticleLanguage,L("选择语言","Language"));
        Option(L("自动翻译","Auto-translate"),L("阅读外文词条时在后台翻译，已缓存的译文会直接显示。","Translate while reading and reuse local translations."),
            s.AutoTranslateWiki,()=>{
                if(s.AutoTranslateWiki)Save(Settings with {AutoTranslateWiki=false,WikiTranslationChoiceMade=true});
                else WikiUISystem.EditArticleLanguage();
            });
        if(AdventureChat.Facade is {} facade)
        {
            if(s.AutoTranslateWiki)
            {
                Option(L("自动翻译新模组","Translate new mods"),
                    L("下次进世界时，缺译的名称、说明和条件将分批发给 AI。大模组可能产生较多费用。",
                      "On world entry, send missing names, tips and conditions to AI in batches. Large mods can cost more."),
                    s.AutoTranslateNewMods,()=>Save(Settings with {AutoTranslateNewMods=!s.AutoTranslateNewMods}));
                if(s.AutoTranslateNewMods)
                {
                    var row=AdventureLayout.Row();
                    newModProgress=AdventureLayout.Place(row,new UIText("",.72f),2,6,Math.Max(80,lastWidth-180),23);
                    AdventureLayout.Button(row,lastWidth-169,115,L("重新检查","Check again"),()=>{if(!facade.AutoRunning)facade.PauseNewMods();});
                    list.Add(row);
                }
            }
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
            Text(L("批量翻译会调用当前配置的 AI 服务，可随时停止。","Batch translation uses the configured AI service. You can stop it at any time."));
            RefreshBatch(tr);
        }
    }

    private void RefreshBatch(WikiTranslationService translator)
    {
        if(batchButton==null || batchProgress==null)return;
        if(newModProgress!=null && AdventureChat.Facade is {} facade)
        {
            var p=facade.NewMods.Progress;
            string label=!WikiTranslateBarElement.Ready?L("配置并启用 AI 后继续","Waiting for AI setup"):
                facade.AutoFailed?L("已暂停，请检查连接或译文后重试","Paused. Check the connection or translation."):
                facade.AutoRunning?L("正在检查新模组","Checking new mods"):
                p.Total>0?L("已完成","Complete"):L("暂无需要翻译的新模组","No new mods need translation");
            if(p.Total>0)label+=$"    {p.Mod}    {p.Done}/{p.Total}";
            if(newModProgress.Text!=label)newModProgress.SetText(label);
        }
        batchButton.Label=translator.BatchRunning?L("停止批量翻译","Stop Batch Translate"):L("一键翻译外文词条","Batch Translate Foreign Entries");
        if(batchProgress.Text!=translator.BatchStatus)batchProgress.SetText(translator.BatchStatus);
    }
    public override void Update(GameTime time)
    {
        TickLibrary();
#if WIKI_LOCAL_COMPANION
        CheckCompanion();
#endif
        if(section==Section.General && (shownRevision!=UiLanguageSession.Revision || shownCount!=UiLanguageSession.Count || shownBusy!=UiLanguageSession.Busy))
        {
            shownRevision=UiLanguageSession.Revision;shownCount=UiLanguageSession.Count;shownBusy=UiLanguageSession.Busy;
            rebuild=true;
        }
        // A manual endpoint edit may change the provider. Never steal focus mid-edit.
        if(section==Section.Connection && staged==null && displayedProvider!=Settings.ProviderPreset &&
            !Focused && dirty.Count==0)rebuild=true;
        if(AdventureChat.Facade is {} facade)RefreshBatch(facade.Translator);
        int w=(int)GetDimensions().Width;
        if(w>100 && (w!=lastWidth || rebuild)){Commit();rebuild=false;lastWidth=w;Build();}
        if(scroll.MaxViewSize>scroll.ViewSize)
        {
            if(scroll.Parent==null){Append(scroll);scroll.Recalculate();}
        }
        else if(scroll.Parent!=null)scroll.Remove();
        base.Update(time);
        if(!locked && DateTimeOffset.UtcNow-editTime>TimeSpan.FromMilliseconds(550))Commit();
    }
    protected override void DrawSelf(SpriteBatch sb)
    {
        var b=GetDimensions().ToRectangle();VanillaWikiTheme.DrawVanillaBox(sb,b,VanillaWikiTheme.WindowBg,VanillaWikiTheme.WindowBorder);
        string status=notice.Length>0?notice:section==Section.Connection?AdventureChat.Notice:"";
        if(status.Length>0)VanillaWikiTheme.DrawBorderedText(sb,status,new Vector2(b.X+12,b.Bottom-24),
            VanillaWikiTheme.TextSecondary,Math.Min(0.72f,(b.Width-24)/Math.Max(1f,VanillaWikiTheme.MeasureText(status,1).X)));
    }
}
