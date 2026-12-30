using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

public sealed partial class WikiUISystem
{
    private UserInterface languageInterface=null!;
    private WikiTranslationPrompt? languagePrompt;
    private bool promptedConnection,promptedArticle,articleVisible,promptAfterTest,promptInWiki;
    private static bool Chosen=>AdventureChat.Settings.WikiTranslationChoiceMade || AdventureChat.Settings.AutoTranslateWiki;
    internal static void SawForeignArticle()=>ModContent.GetInstance<WikiUISystem>().articleVisible=true;
    internal static void TestedConnection()=>ModContent.GetInstance<WikiUISystem>().promptAfterTest=true;
    internal static void EditArticleLanguage()=>ModContent.GetInstance<WikiUISystem>().ShowLanguagePrompt();
    private void ShowLanguagePrompt()
    {
        if(languagePrompt!=null)return;
        WikiTextField.Active?.Blur();
        var settings=AdventureChat.Settings;
        promptInWiki=IsWikiOpen;
        pointerCapture=null;
        languagePrompt=new WikiTranslationPrompt(WikiTranslationService.CurrentTargetLang,AiPlannerService.IsConfigured(settings),settings.AiEnabled,ChooseLanguage);
        languageInterface.SetState(languagePrompt);
    }
    private void DismissLanguage()
    {
        if(languagePrompt==null)return;
        WikiTextField.Active?.Blur();
        languagePrompt=null;
        languageInterface.SetState(null);
    }
    private void ChooseLanguage(TranslationAnswer answer,string code)
    {
        var s=AdventureChat.Settings;
        if(answer==TranslationAnswer.Automatic && !AiPlannerService.IsConfigured(s))answer=TranslationAnswer.Setup;
        DismissLanguage();
        if(answer==TranslationAnswer.Later)return;
        if(answer==TranslationAnswer.Setup)
        {
            AdventureChat.Save(s with {WikiTargetLanguage=code});
            promptedConnection=false;
            if(!isOpen)OpenWiki(false);
            CloseQuickSearch();CloseAiPlanner();
            mainState?.SetupTranslation();
            return;
        }
        bool auto=answer==TranslationAnswer.Automatic;
        AdventureChat.Save(s with {WikiTargetLanguage=code,WikiTranslationChoiceMade=true,AutoTranslateWiki=auto,AiEnabled=auto||s.AiEnabled});
        mainState?.RefreshTranslation();
        if(isQuickOpen)quickState?.RefreshTranslation();
    }
    private bool TickLanguage(GameTime time)
    {
        bool article=articleVisible && (isQuickOpen || isOpen && mainState?.PageName=="encyclopedia");
        articleVisible=false;
        if(languagePrompt!=null && (promptInWiki&&!IsWikiOpen || Main.LocalPlayer.dead || Main.mapFullscreen ||
            Main.ingameOptionsWindow || Main.inFancyUI || Main.drawingPlayerChat))DismissLanguage();
        if(languagePrompt==null && !Chosen && boundFacade!=null && Main.LocalPlayer.active && !Main.LocalPlayer.dead && !Main.inFancyUI &&
            !Main.ingameOptionsWindow && !Main.mapFullscreen && !Main.drawingPlayerChat &&
            WikiTextField.Active==null && !Main.mouseLeft && !Main.mouseRight && pointerCapture==null)
        {
            bool connection=!promptedConnection && (WikiTranslateBarElement.Ready || promptAfterTest);
            if(connection || article && !promptedArticle)
            {
                promptedConnection|=connection;promptedArticle|=article;promptAfterTest=false;
                ShowLanguagePrompt();
            }
        }
        if(languagePrompt==null)return false;
        languageInterface.Update(time);
        return true;
    }
}
