using Microsoft.Xna.Framework;
using ReLogic.Localization.IME;
using ReLogic.OS;
using Terraria;
using Terraria.GameInput;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal abstract class WikiTextField:UIElement
{
    internal static WikiTextField? Active {get;private set;}
    protected static IImeService Ime=>Platform.Get<IImeService>();
    protected bool Editing=>Ime.IsCandidateListVisible || !string.IsNullOrEmpty(Ime.CompositionString);
    protected readonly ImeTextEntryState imeState=new();
    public bool Focused {get;private set;}
    internal bool ImeOwnsKeys=>Focused && (Editing || imeState.WasEditing);
    protected virtual Rectangle CandidateAnchor=>GetDimensions().ToRectangle();
    protected virtual bool HideCandidates=>false;

    protected void BeginInput()
    {
        Active?.Blur(); Active=this;Focused=true;
        ClaimTextInput();Main.clrInput();
    }
    internal void ClaimTextInput()
    {
        Main.CurrentInputTextTakerOverride=this;
        PlayerInput.WritingText=true;Main.instance.HandleIME();
    }
    public virtual void Blur()
    {
        Focused=false;imeState.Reset();
        if(Active==this)Active=null;
        if(ReferenceEquals(Main.CurrentInputTextTakerOverride,this))
        {
            Main.CurrentInputTextTakerOverride=null;PlayerInput.WritingText=false;Main.instance.HandleIME();
        }
    }
    internal virtual void CancelEditing()=>Blur();
    internal abstract void DeliverSubmit();
    internal void DrawCandidates()
    {
        if(!Focused || HideCandidates || !Ime.IsCandidateListVisible)return;
        var r=CandidateAnchor;
        float bottom=r.Top>=40?r.Top-3:Math.Min(Main.screenHeight-2,r.Bottom+34);
        float width=14f;
        for(uint i=0;i<Ime.CandidateCount;i++)
            width+=VanillaWikiTheme.MeasureText($"{i+1,2}: {Ime.GetCandidate(i)}  ",0.85f).X+14f;
        Main.instance.DrawWindowsIMEPanel(new Vector2(Math.Clamp(r.Left+6f,0f,Math.Max(0f,Main.screenWidth-width)),bottom));
    }
}
