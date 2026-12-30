using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Text.Json;
using Terraria;
using Terraria.GameContent;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class AdventureChatView
{
    private AiQuestionOptions selection=new();
    private bool direct,fromInput;
    private string? waiting;
    private QuestionBar optionsButton=null!;
    private DirectSwitch directButton=null!;
    private QuestionMenu? questionMenu;
    private static AdventureChatView? modal;
    private string ProfilePath=>Path.Combine(Main.SavePath,"TerrariaInGameWiki","Questions",Full?"full.json":"quick.json");
    private void LoadOptions()
    {
        try
        {
            var file=new FileInfo(ProfilePath);
            if(file.Exists && file.Length<8192 && JsonSerializer.Deserialize<AiAskProfile>(File.ReadAllText(file.FullName),WikiBundles.Json) is {} profile)
            {
                direct=profile.Direct;selection=(profile.Options??new AiQuestionOptions()).ForMode(mode);
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){direct=false;}
    }
    private void StoreOptions()
    {
        try{Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath)!);WikiFiles.WriteJson(ProfilePath,new AiAskProfile(direct,selection));}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Main.NewText(WikiUi.T("提问选项仅本次有效，无法保存到本地。","Could not save options. They apply to this session only."));}
    }
    private void BuildQuestionControls()
    {
        LoadOptions();
        optionsButton=new QuestionBar(this);
        directButton=new DirectSwitch(WikiUi.T("默认直发","Send directly"),()=>direct,()=>{direct=!direct;StoreOptions();revision=-1;});
        Append(optionsButton);Append(directButton);
    }
    private void LayoutQuestionControls(int w,int h)
    {
        int cut=w<500?118:140;
        optionsButton.Left.Set(6,0);optionsButton.Top.Set(-71,1);
        optionsButton.Width.Set(Math.Min(Full?254:344,w-cut-18),0);optionsButton.Height.Set(33,0);
        directButton.Left.Set(-cut-6,1);directButton.Top.Set(-71,1);
        directButton.Width.Set(cut,0);directButton.Height.Set(33,0);
        questionMenu?.Arrange(w,h);
    }
    private void RequestQuestion(string raw,bool clear)
    {
        if(waiting!=null || invitation)return;
        if(Full && string.IsNullOrWhiteSpace(raw)){input.Focus();return;}
        fromInput=clear;
        if(direct && !string.IsNullOrWhiteSpace(selection.Question(raw)))
        {
            CompleteQuestion(raw,selection);return;
        }
        waiting=raw;
        OpenQuestionMenu();
    }
    private void CompleteQuestion(string raw,AiQuestionOptions selected)
    {
        selected=selected.ForMode(mode);
        var question=selected.Question(raw);
        if(string.IsNullOrWhiteSpace(question))return;
        if(selected.SafeTopic==4 && !string.IsNullOrWhiteSpace(entryReference()))question+=" "+entryReference();
        // Completion is delivered on the UI thread only for the originating
        // request. Never overwrite a newer draft, even one deliberately erased.
        int submitted=-1;
        void Recover()
        {
            if(editRevision==submitted && input.Text.Length==0 && !input.ImeOwnsKeys)
                input.SetText(raw);
        }
        if(!SendMessage(question,selected.Resolve(question),fromInput && raw.Length!=0?Recover:null))return;
        if(fromInput){input.SetText("");submitted=editRevision;}
        CloseQuestionMenu();revision=-1;
    }
    private void OpenQuestionMenu()
    {
        input.Blur();sessionName.Blur();
        questionMenu?.Remove();questionMenu=new QuestionMenu(this,selection,waiting!=null);
        Append(questionMenu);modal=this;revision=-1;
        var dims=GetDimensions();questionMenu.Arrange((int)dims.Width,(int)dims.Height);questionMenu.Recalculate();
    }
    internal static bool CancelQuestion()
    {
        if(modal==null)return false;
        modal.CloseQuestionMenu();return true;
    }
    private void CloseQuestionMenu()
    {
        if(modal==this)modal=null;
        waiting=null;questionMenu?.Remove();questionMenu=null;revision=-1;
    }
    private void AddQuestionBlock(AiQuestionOptions choices)
    {
        var panel=new QuestionBlock(choices);
        var label=new InlineFlowElement([new TextInline((choices.SafeTopic<0?WikiUi.T("回答方式   ","Reply style   "):WikiUi.T("本轮选项   ","This turn   "))+Caption(choices),HexColor:"#FFD87C"),
            new TextInline("\n"+Detail(choices)+(choices.BoardId==null?"":WikiUi.T("\n引用画板 · ","\nBoard · ")+choices.BoardName),HexColor:"#B5D9F3")],_=>{},.74f);
        float length=label.Reflow(Math.Max(40,width-58));
        AdventureLayout.Place(panel,label,45,6,width-58,length);
        panel.Height.Set(length+12,0);
        Add(panel);
    }
    private sealed class QuestionBlock(AiQuestionOptions choices):UIElement
    {
        protected override void DrawSelf(SpriteBatch sb)
        {
            var r=GetDimensions().ToRectangle();
            int depth=choices.SafeDepth;
            if(IsMouseHovering && WikiUi.Chinese)WikiHover.Offer(this,null,choices.Description);
            sb.Draw(TextureAssets.MagicPixel.Value,new Rectangle(r.X+2,r.Y+5,2,r.Height-10),LevelColors[depth]);
            DrawOptionIcon(sb,LevelIcons[depth],r.X+23,r.Center.Y,26);
        }
    }
}
