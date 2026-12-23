namespace TerrariaInGameWiki;

public sealed partial class AiPlannerService
{
    private static string? Origin(string endpoint)=>Uri.TryCreate(endpoint,UriKind.Absolute,out var uri) &&
        uri.Scheme is "http" or "https" ? uri.GetComponents(UriComponents.SchemeAndServer,UriFormat.UriEscaped):null;
    private static string? BoundOrigin(AiPlannerSettings saved)=>saved.ApiKeyOrigin??Origin(saved.EndpointUrl);
    private static AiPlannerSettings Visible(AiPlannerSettings saved)=>
        BoundOrigin(saved)==Origin(saved.EndpointUrl)?saved:saved with {ApiKey=""};

    public AiPlannerSettings LoadSettings(){lock(settingsLock)return Visible(ReadStored());}
    public void SaveSettings(AiPlannerSettings settings)=>SaveSettings(settings,false);
    public void SaveSettings(AiPlannerSettings settings,bool allowClearApiKey)
    {
        lock(settingsLock)
        {
            var saved=ReadStored();
            string key=settings.ApiKey?.Trim()??"";
            string? origin=Origin(settings.EndpointUrl);
            bool reuse=key.Length==0 && !allowClearApiKey || key.Length>0 && key==saved.ApiKey;
            if(reuse && !string.IsNullOrEmpty(saved.ApiKey))
            {
                key=saved.ApiKey;
                origin=BoundOrigin(saved);
            }
            WikiFiles.WriteJson(settingsPath,settings with {TimeoutConfigured=true,ApiKey=key,ApiKeyOrigin=key.Length>0?origin:null,
                CustomPersonas=AiPromptCatalog.Personas(settings).Where(p=>!p.IsBuiltIn).ToArray()});
        }
    }
    private AiPlannerSettings ForRequest(AiPlannerSettings input,out string[] secrets)
    {
        lock(settingsLock)
        {
            var stored=ReadStored();
            secrets=new[]{stored.ApiKey,input.ApiKey?.Trim()??""}.Where(k=>k.Length>0).Distinct().OrderByDescending(k=>k.Length).ToArray();
            if(string.IsNullOrWhiteSpace(stored.ApiKey))return input;
            string? origin=Origin(input.EndpointUrl);
            if(origin!=BoundOrigin(stored) && input.ApiKey?.Trim()==stored.ApiKey)
                return input with {ApiKey=""};
            return input;
        }
    }
    private static string Redact(string text,IReadOnlyList<string> secrets)
    {
        foreach(var secret in secrets)text=text.Replace(secret,"[已隐藏]",StringComparison.Ordinal);
        return text;
    }
    public IReadOnlyList<AiPersonaPreset> GetAllPersonas()=>AiPromptCatalog.Personas(LoadSettings());
    public bool UpsertCustomPersona(AiPersonaPreset persona)
    {
        if(string.IsNullOrWhiteSpace(persona.Id) || string.IsNullOrWhiteSpace(persona.Name) ||
            persona.IsBuiltIn || AiPromptCatalog.Reserved(persona.Id.Trim()))return false;
        lock(settingsLock)
        {
            var s=ReadStored();
            var all=AiPromptCatalog.Personas(s).Where(p=>!p.IsBuiltIn).ToList();
            var normalized=persona with {Id=persona.Id.Trim(),Name=persona.Name.Trim()};
            int index=all.FindIndex(p=>p.Id==normalized.Id);
            if(index<0)all.Add(normalized);
            else if(all[index]==normalized)return false;
            else all[index]=normalized;
            WikiFiles.WriteJson(settingsPath,s with {CustomPersonas=all});return true;
        }
    }
    public bool DeleteCustomPersona(string id)
    {
        lock(settingsLock)
        {
            var s=ReadStored();
            if(AiPromptCatalog.Reserved(id) || !s.CustomPersonas.Any(p=>p.Id==id))return false;
            WikiFiles.WriteJson(settingsPath,s with {CustomPersonas=s.CustomPersonas.Where(p=>p.Id!=id).ToArray(),
                ActivePersonaId=s.ActivePersonaId==id?"nameless":s.ActivePersonaId});return true;
        }
    }
    internal IReadOnlyList<WikiInline> ParseReplyParagraph(string text,string? question)=>richText.Parse(text,question);
    public IReadOnlyList<WikiInline> ParseAssistantRichText(string assistantText)=>richText.Parse(assistantText);
}
