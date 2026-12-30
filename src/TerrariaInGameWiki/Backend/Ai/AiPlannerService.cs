using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

public sealed partial class AiPlannerService : IAiPlannerService, IDisposable
{
    private readonly object settingsLock=new();
    private readonly AiSessionStore sessions;
    private AiPlannerService? minimal,popup,quickTab;
    private readonly AiReplyRichText richText;
    private readonly string settingsPath;
    private readonly Func<AiContextSnapshot> capture;
    private readonly Func<string?> worldKey;
    private readonly Action checkGameThread;
    private readonly PlannerService planner;
    private readonly TodoService todos;
    private readonly AiPlanParser parser;
    private readonly HttpClient client;
    internal AgentEnvironment Agent {get;}
    public event Action<AiActivityProgress>? ToolProgress;

    internal AiPlannerService(string directory,IWikiRepository repository,IWikiSearchEngine search,PlannerService planner,
        TodoService todos,Func<AiContextSnapshot> capture,Func<string?> worldKey,Action checkGameThread,HttpMessageHandler? handler=null,AgentEnvironment? agent=null)
    {
        Agent=agent??new AgentEnvironment(directory,repository,search,planner,todos);
        settingsPath=Path.Combine(directory,"ai_settings.json");
        this.capture=capture;
        this.worldKey=worldKey;
        this.checkGameThread=checkGameThread;
        this.planner=planner;
        this.todos=todos;
        parser=new(repository,search);
        richText=new(repository,parser.ResolveExact);
        sessions=new(directory,worldKey);
        client=new(handler??new SocketsHttpHandler {AllowAutoRedirect=false,UseCookies=false,ConnectTimeout=TimeSpan.FromSeconds(10)})
            {Timeout=Timeout.InfiniteTimeSpan,MaxResponseContentBufferSize=2*1024*1024};
    }
    private AiPlannerService(AiPlannerService owner)
    {
        Agent=owner.Agent;parser=owner.parser;richText=owner.richText;planner=owner.planner;todos=owner.todos;
        capture=owner.capture;worldKey=owner.worldKey;checkGameThread=owner.checkGameThread;
        settingsPath=owner.settingsPath;settingsLock=owner.settingsLock;client=owner.client;
        sessions=new("",worldKey,memoryOnly:true);
    }
    internal AiPlannerService ForMode(AiChatMode mode)
    {
        if(sessions.MemoryOnly || mode==AiChatMode.FullK)return this;
        lock(settingsLock)return mode switch {AiChatMode.MinimalL=>minimal??=new(this),AiChatMode.PlannerPopup=>popup??=new(this),_=>quickTab??=new(this)};
    }
    internal AiPlannerService NewQuickWindow()=>new(this);
    internal void ClearPortable(){if(sessions.MemoryOnly)sessions.WorldChanged();}
    internal string ReadableReply(AiStoredMessage m)=>m.Role=="assistant"?richText.CleanNarration(m.ReadableContent()):m.Content;
    private AiAssistantTurn ParseReply(string text,string world)
    {
        var turn=parser.Parse(text,world);
        return turn with {AssistantText=richText.CleanNarration(turn.AssistantText)};
    }
    internal void WorldChanged(){sessions.WorldChanged();minimal?.ClearPortable();popup?.ClearPortable();quickTab?.ClearPortable();Agent.Dispatcher.DrainCancelled();}
    public void Dispose(){if(sessions.MemoryOnly){ClearPortable();return;}WorldChanged();client.Dispose();}

    private AiPlannerSettings ReadStored()
    {
        try
        {
            using var stream=File.OpenRead(settingsPath);
            var saved=JsonSerializer.Deserialize<AiPlannerSettings>(stream,WikiBundles.Json)??new();
            // Before 1.1.3 even unedited loopback presets serialized the cloud default.
            if(!saved.TimeoutConfigured && saved.IsLocal && saved.TimeoutSeconds==AiPlannerSettings.CloudTimeout)
                saved=saved with {TimeoutSeconds=saved.DefaultTimeout};
            return saved with {ApiKey=saved.ApiKey?.Trim()??"",CustomPersonas=saved.CustomPersonas??[]};
        }
        catch(FileNotFoundException) { return new(); }
        catch(DirectoryNotFoundException) { return new(); }
        catch(JsonException) { throw new InvalidDataException("AI 配置格式无效。"); }
    }


    public AiContextSnapshot CaptureContext()
    {
        checkGameThread();
        return capture();
    }

    internal static bool IsConfigured(AiPlannerSettings settings) => Validate(settings,out _) == null;

    private static string? Validate(AiPlannerSettings settings,out Uri? endpoint)
    {
        if(!Uri.TryCreate(settings.EndpointUrl,UriKind.Absolute,out endpoint) || endpoint.Host.Length==0 ||
            endpoint.UserInfo.Length>0 || endpoint.Fragment.Length>0 ||
            !(endpoint.Scheme==Uri.UriSchemeHttps || endpoint.Scheme==Uri.UriSchemeHttp && AiProviderImporter.IsLoopback(endpoint)))
            return WikiL10n.T("远程端点须使用 HTTPS，本机回环端点可使用 HTTP。请检查端点地址。","Remote endpoints must use HTTPS; localhost may use HTTP. Please check the endpoint URL.");
        if(string.IsNullOrWhiteSpace(settings.Model)) return WikiL10n.T("请填写模型名称。","Please enter a model name.");
        bool keyOptional=AiProviderImporter.IsLoopback(endpoint) ||
            AiPlannerPresets.Find(settings.ProviderPreset) is {RequiresApiKey:false};
        if(string.IsNullOrWhiteSpace(settings.ApiKey) && !keyOptional)
            return WikiL10n.T("请先填写 API Key。","Please enter your API key.");
        if(settings.ApiKey?.Any(char.IsControl)==true) return WikiL10n.T("API Key 格式无效。","Invalid API key format.");
        return null;
    }

    private sealed record ToolCall(string Id,string Name,string Arguments);
    private sealed record WireReply(string? Content=null,string? Error=null,List<ToolCall>? Calls=null,bool Unsupported=false,string? Continuation=null,bool MalformedToolText=false);
    private static bool NativeDeepSeek(AiPlannerSettings s)=>Uri.TryCreate(s.EndpointUrl,UriKind.Absolute,out var uri) &&
        uri.Scheme=="https" && uri.Host.Equals("api.deepseek.com",StringComparison.OrdinalIgnoreCase);
    private static bool NativeWeb(AiPlannerSettings s)=>NativeDeepSeek(s) && s.Model.Equals("deepseek-flash",StringComparison.OrdinalIgnoreCase);
    private bool OfferWeb(AiPlannerSettings s)=>!sessions.MemoryOnly && s.FullWebSearch && (NativeWeb(s) || Agent.OnlineLookup!=null);
    private static Dictionary<string,object?> Message(string role,string? text)=>new(){["role"]=role,["content"]=text};
    private async Task<(string? Content,string? Error)> Request(AiPlannerSettings settings,List<AiChatMessage> messages,bool probe,CancellationToken token,int? budget=null)
    {
        var reply=await Exchange(settings,messages.Select(m=>Message(m.Role,m.Content)).ToList(),probe,token,budget,null).ConfigureAwait(false);
        return (reply.Content,reply.Error);
    }
    internal Task<(string? Content,string? Error)> CompleteRawAsync(AiPlannerSettings settings,string systemPrompt,string userPrompt,CancellationToken token,int? maxTokens=null)=>
        Request(settings with {FullDeepThinking=false,FullWebSearch=false},[new("system",systemPrompt),new("user",userPrompt)],probe:false,token,maxTokens);
    private static bool RejectsTools(int status,string body)
    {
        if(status is not (400 or 422 or 501))return false;
        string text=body.ToLowerInvariant();
        try
        {
            using var error=JsonDocument.Parse(body);var root=error.RootElement;
            if(root.ValueKind==JsonValueKind.Object && root.TryGetProperty("error",out var e) && e.ValueKind==JsonValueKind.Object){
                string? Field(string k)=>e.TryGetProperty(k,out var v) && v.ValueKind==JsonValueKind.String?v.GetString():null;
                if(Field("param") is "tools" or "tool_choice" && Field("code") is "unsupported_parameter" or "unknown_parameter")return true;
                text=Field("message")?.ToLowerInvariant()??text;}
        }catch(JsonException){}
        if(text.Contains("schema") || text.Contains("tools[") || text.Contains("tools.0"))return false;
        const string feature="(?:tools|tool_choice|tool use|tool calling|function[ _-]calling|function[ _-]calls)";
        return System.Text.RegularExpressions.Regex.IsMatch(text,
            @"(?:does not support|doesn't support|not support|unsupported (?:parameter|feature)|unknown parameter|unrecognized (?:request )?argument(?: supplied)?)\s*[:'""` ]*"+feature+
            @"\b|\b"+feature+@"['""` ]*(?:(?:are|is) )?(?:not supported|unsupported|not available|not implemented|not permitted)|不支持\s*(?:工具调用|函数调用|tools|function calling)");
    }

    private async Task<WireReply> Exchange(AiPlannerSettings settings,List<Dictionary<string,object?>> messages,bool probe,
        CancellationToken token,int? budget,string? toolChoice,bool webLookup=false)
    {
        string[] secrets;
        try{settings=ForRequest(settings,out secrets);}
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException){return new(Error:WikiL10n.T("无法读取本地 AI 配置。","Cannot read local AI settings."));}
        string? invalid=Validate(settings,out var endpoint);if(invalid!=null)return new(Error:invalid);
        if(AiProviderImporter.IsAnthropic(settings))
            return await ExchangeAnthropic(settings,endpoint!,messages,probe,token,budget,toolChoice,secrets).ConfigureAwait(false);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        var key=settings.ApiKey?.Trim()??"";
        try
        {
            int maxTokens=budget??(probe?16:settings.MaxOutputTokens);
            while(true)
            {
                timeout.Token.ThrowIfCancellationRequested();
                var clean=messages.Select(m=>{
                    var copy=new Dictionary<string,object?>(m);
                    if(copy.GetValueOrDefault("content") is string content)copy["content"]=Redact(content,secrets);
                    return copy;}).ToArray();
                var payload=new Dictionary<string,object?>{["model"]=Redact(settings.Model,secrets),["messages"]=clean,
                    ["temperature"]=settings.Temperature,["max_tokens"]=maxTokens,["stream"]=false};
                if(NativeDeepSeek(settings))
                    payload["thinking"]=new{type=!probe && !sessions.MemoryOnly && settings.FullDeepThinking?"enabled":"disabled"};
                if(webLookup)payload["tools"]=new[]{new{type="deepseek_web_search"}};
                else if(toolChoice!=null){payload["tools"]=AgentToolCatalog.For(settings,OfferWeb(settings));payload["tool_choice"]=toolChoice;}
                using var request=new HttpRequestMessage(HttpMethod.Post,endpoint){Content=new StringContent(JsonSerializer.Serialize(payload),Encoding.UTF8,"application/json")};
                if(key.Length>0)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
                if(endpoint!.Host.Equals("openrouter.ai",StringComparison.OrdinalIgnoreCase))
                    request.Headers.TryAddWithoutValidation("X-Title","TerrariaInGameWiki");
                using var response=await client.SendAsync(request,timeout.Token).ConfigureAwait(false);
                var body=await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                if(!response.IsSuccessStatusCode)
                {
                    int code=(int)response.StatusCode;
                    if(code is 400 or 413 or 422 or 500 && ContextExceeded(body))return new(Error:ContextError());
                    if(toolChoice!=null && RejectsTools(code,body))return new(Unsupported:true);
                    if(code==400 && maxTokens>4096 && OutputLimitError(body)){maxTokens=4096;continue;}
                    return new(Error:FormatHttpError(code));
                }
                using var json=JsonDocument.Parse(body);
                if(json.RootElement.ValueKind==JsonValueKind.Object && json.RootElement.TryGetProperty("error",out var error) &&
                    ContextExceeded(error.GetRawText()))return new(Error:ContextError());
                if(json.RootElement.ValueKind!=JsonValueKind.Object || !json.RootElement.TryGetProperty("choices",out var choices) ||
                    choices.ValueKind!=JsonValueKind.Array || choices.GetArrayLength()==0 || choices[0].ValueKind!=JsonValueKind.Object ||
                    !choices[0].TryGetProperty("message",out var msg) || msg.ValueKind!=JsonValueKind.Object)return new(Error:WikiL10n.T("端点未返回有效的聊天回复。","No usable reply. Check the model and try again."));
                if(probe)return new(Content:"OK");
                string? content=msg.TryGetProperty("content",out var c) && c.ValueKind==JsonValueKind.String?Redact(c.GetString()!,secrets):null;
                if(webLookup)
                {
                    bool used=msg.TryGetProperty("server_tool_calls",out var callsUsed) && callsUsed.ValueKind==JsonValueKind.Array && callsUsed.GetArrayLength()>0;
                    if(!used)return new(Error:WikiL10n.T("服务商未返回联网检索证据。","The provider returned no web search evidence."));
                    var urls=new List<string>();
                    if(msg.TryGetProperty("annotations",out var annotations) && annotations.ValueKind==JsonValueKind.Array)
                        foreach(var a in annotations.EnumerateArray())
                            if(a.TryGetProperty("url_citation",out var citation) && citation.TryGetProperty("url",out var u) && u.ValueKind==JsonValueKind.String &&
                                Uri.TryCreate(u.GetString(),UriKind.Absolute,out var uri) && uri.Scheme is "https" or "http" && urls.Count<8)urls.Add(uri.AbsoluteUri);
                    if(urls.Count>0)content+="\n"+string.Join("\n",urls.Distinct());
                }
                int marker=AiToolText.Find(content);
                if(toolChoice!=null && msg.TryGetProperty("tool_calls",out var tc) && tc.ValueKind==JsonValueKind.Array && tc.GetArrayLength()>0)
                {
                    if(tc.GetArrayLength()>24)return new(Error:WikiL10n.T("单轮工具调用超过上限，本轮未提交。","Too many tool calls. No changes were applied."));
                    var calls=new List<ToolCall>();var ids=new HashSet<string>();
                    foreach(var item in tc.EnumerateArray())
                    {
                        if(item.ValueKind!=JsonValueKind.Object || !item.TryGetProperty("type",out var type) || type.ValueKind!=JsonValueKind.String || type.GetString()!="function" || !item.TryGetProperty("function",out var fn) || fn.ValueKind!=JsonValueKind.Object ||
                            !item.TryGetProperty("id",out var id) || id.ValueKind!=JsonValueKind.String || id.GetString() is not {Length:>0 and <=200} callId ||
                            !ids.Add(callId) || !fn.TryGetProperty("name",out var n) || n.ValueKind!=JsonValueKind.String ||
                            n.GetString() is not {Length:>0 and <=100} name || !fn.TryGetProperty("arguments",out var a) || a.ValueKind!=JsonValueKind.String ||
                            a.GetString() is not {Length:<=65536} args)return new(Error:WikiL10n.T("工具调用格式无效，本轮未提交。","Invalid tool call. No changes were applied."));
                        calls.Add(new(Redact(callId,secrets),Redact(name,secrets),Redact(args,secrets)));
                    }
                    string? continuation=msg.TryGetProperty("reasoning_content",out var extra) && extra.ValueKind==JsonValueKind.String
                        ?Redact(extra.GetString()!,secrets):null;
                    return new(marker<0?content:content![..marker],Calls:calls,Continuation:continuation);
                }
                if(marker>=0)return new(Error:AiToolText.Invalid,MalformedToolText:true);
                if(string.IsNullOrWhiteSpace(content)&&choices[0].TryGetProperty("finish_reason",out var end)&&end.ValueKind==JsonValueKind.String&&end.GetString()=="length")
                    return new(Error:WikiL10n.T("模型用完输出额度，未返回正文。请增大最大输出或在模型端减少推理。","No answer before the output limit. Increase Max tokens or reduce model reasoning."));
                return !string.IsNullOrWhiteSpace(content)?new(Content:content):new(Error:WikiL10n.T("端点未返回有效的聊天回复。","No usable reply. Check the model and try again."));
            }
        }
        catch(OperationCanceledException){return new(Error:CancelledOrTimedOut(settings,token,timeout));}
        catch(HttpRequestException){return new(Error:ConnectionError(settings));}
        catch(JsonException){return new(Error:WikiL10n.T("端点返回的 JSON 格式无效。","Endpoint returned invalid JSON."));}
        catch(FormatException){return new(Error:WikiL10n.T("请求配置格式无效。","Invalid request configuration."));}
    }

    private static string ConnectionError(AiPlannerSettings settings)=>settings.IsLocal
        ? WikiL10n.T("无法连接本机服务。请启动本地 API 服务并核对端口。","Cannot connect locally. Start the API server and check the port.")
        : WikiL10n.T("无法连接服务，请检查网络和端点。","Unable to connect. Check network and endpoint URL.");

    private static string CancelledOrTimedOut(AiPlannerSettings settings,CancellationToken caller,CancellationTokenSource deadline)
    {
        if(caller.IsCancellationRequested)return WikiL10n.T("请求已取消。","Request cancelled.");
        if(!deadline.IsCancellationRequested)return WikiL10n.T("连接超时。请检查服务是否启动、地址和端口是否正确。",
            "Connection timed out. Check the server, address and port.");
        return WikiL10n.T($"等待模型回复超时（{settings.TimeoutSeconds} 秒）。请预加载模型、减少输出或延长超时。",
            $"No reply within {settings.TimeoutSeconds}s. Preload the model, lower Max Tokens or increase Timeout.");
    }

    private static string ContextError()=>WikiL10n.T("模型上下文不足。请新建对话、减少历史消息或增大模型上下文。",
        "Context limit reached. Start a new chat, send less history or load a larger context.");

    private static bool ContextExceeded(string body)
    {
        var text=body.ToLowerInvariant();
        return text.Contains("context_length_exceeded") || text.Contains("context_window_exceeded") ||
            text.Contains("context overflows") || text.Contains("context overflow") ||
            text.Contains("prompt is too long") || text.Contains("prompt too long") || text.Contains("input is too long") ||
            text.Contains("上下文长度超") || text.Contains("超出上下文") ||
            (text.Contains("context length") || text.Contains("context window") || text.Contains("context size") || text.Contains("n_ctx")) &&
            (text.Contains("exceed") || text.Contains("too long") || text.Contains("greater than") || text.Contains("larger than") ||
             text.Contains("maximum context") || text.Contains("only ") || text.Contains("does not fit"));
    }

    private static string FormatHttpError(int code)=>code switch
    {
        408 or 504=>WikiL10n.T("服务端等待超时。请检查模型负载或缩短输出。","Server timed out. Check model load or shorten the reply."),
        401=>WikiL10n.T("鉴权失败（401），请检查 API Key。","Authentication failed (401). Please check your API key."),
        402=>WikiL10n.T("余额不足（402），请检查服务商账户。","Insufficient balance (402). Please check your provider account."),
        403=>WikiL10n.T("拒绝访问（403），请检查密钥权限或地区限制。","Access forbidden (403). Check key permissions or region restrictions."),
        429=>WikiL10n.T("请求过于频繁（429），请稍后重试。","Rate limited (429). Please retry shortly."),
        _=>WikiL10n.T($"服务端返回 HTTP {code}。请检查模型与端点。",$"Server returned HTTP {code}. Please check model and endpoint.")
    };

    private async Task<WireReply> ExchangeAnthropic(AiPlannerSettings settings,Uri endpoint,List<Dictionary<string,object?>> messages,
        bool probe,CancellationToken token,int? budget,string? toolChoice,string[] secrets)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        var key=settings.ApiKey?.Trim()??"";
        try
        {
            var systemParts=new List<string>();
            var anthMessages=new List<Dictionary<string,object?>>();
            foreach(var m in messages)
            {
                string role=m.GetValueOrDefault("role") as string ?? "user";
                string content=m.GetValueOrDefault("content") is string c?Redact(c,secrets):"";
                if(role=="system"){if(content.Length>0)systemParts.Add(content);continue;}
                if(role=="tool")
                {
                    string callId=m.GetValueOrDefault("tool_call_id") as string ?? "";
                    var block=new Dictionary<string,object?>{["type"]="tool_result",["tool_use_id"]=callId,["content"]=content};
                    if(anthMessages.Count>0 && anthMessages[^1]["role"] as string=="user" && anthMessages[^1]["content"] is List<object> prevBlocks)
                        prevBlocks.Add(block);
                    else anthMessages.Add(new(){["role"]="user",["content"]=new List<object>{block}});
                    continue;
                }
                if(role=="assistant" && m.GetValueOrDefault("tool_calls") is IEnumerable<object> tcObj)
                {
                    var blocks=new List<object>();
                    if(content.Length>0)blocks.Add(new Dictionary<string,object?>{["type"]="text",["text"]=content});
                    var serialized=JsonSerializer.SerializeToElement(tcObj);
                    if(serialized.ValueKind==JsonValueKind.Array)
                    {
                        foreach(var tc in serialized.EnumerateArray())
                        {
                            string id=tc.TryGetProperty("id",out var idp)?idp.GetString()??"":"";
                            string name=tc.TryGetProperty("function",out var fn) && fn.TryGetProperty("name",out var np)?np.GetString()??"":"";
                            string argsStr=tc.TryGetProperty("function",out var fn2) && fn2.TryGetProperty("arguments",out var ap)?ap.GetString()??"{}":"{}";
                            JsonElement inputEl;
                            try{using var d=JsonDocument.Parse(argsStr);inputEl=d.RootElement.Clone();}
                            catch(JsonException){using var d=JsonDocument.Parse("{}");inputEl=d.RootElement.Clone();}
                            blocks.Add(new Dictionary<string,object?>{["type"]="tool_use",["id"]=id,["name"]=name,["input"]=inputEl});
                        }
                    }
                    anthMessages.Add(new(){["role"]="assistant",["content"]=blocks});
                    continue;
                }
                if(anthMessages.Count>0 && anthMessages[^1]["role"] as string==role && anthMessages[^1]["content"] is string prevText)
                    anthMessages[^1]["content"]=prevText+"\n\n"+content;
                else anthMessages.Add(new(){["role"]=role,["content"]=content.Length>0?content:" "});
            }
            if(anthMessages.Count==0)anthMessages.Add(new(){["role"]="user",["content"]="Hello"});

            int maxTokens=budget??(probe?16:settings.MaxOutputTokens);
            var payload=new Dictionary<string,object?>
            {
                ["model"]=Redact(settings.Model,secrets),
                ["max_tokens"]=maxTokens,
                ["temperature"]=Math.Clamp(settings.Temperature,0f,1f),
                ["messages"]=anthMessages
            };
            if(systemParts.Count>0)payload["system"]=string.Join("\n\n",systemParts);
            if(toolChoice!=null)
            {
                var specs=AgentToolCatalog.Offered(settings,OfferWeb(settings));
                var anthTools=specs.Select(s=>new Dictionary<string,object?>
                {
                    ["name"]=s.Name,
                    ["description"]=s.Description,
                    ["input_schema"]=new Dictionary<string,object?>
                    {
                        ["type"]="object",
                        ["properties"]=s.Fields,
                        ["required"]=s.Required
                    }
                }).ToArray();
                payload["tools"]=anthTools;
                payload["tool_choice"]=new Dictionary<string,object?>{["type"]=toolChoice switch {"required"=>"any","none"=>"none",_=>"auto"}};
            }
            using var request=new HttpRequestMessage(HttpMethod.Post,endpoint)
                {Content=new StringContent(JsonSerializer.Serialize(payload),Encoding.UTF8,"application/json")};
            if(key.Length>0)request.Headers.TryAddWithoutValidation("x-api-key",key);
            request.Headers.TryAddWithoutValidation("anthropic-version","2023-06-01");
            using var response=await client.SendAsync(request,timeout.Token).ConfigureAwait(false);
            var body=await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            if(!response.IsSuccessStatusCode)
            {
                int code=(int)response.StatusCode;
                if(code is 400 or 413 or 422 or 500 && ContextExceeded(body))return new(Error:ContextError());
                if(toolChoice!=null && RejectsTools(code,body))return new(Unsupported:true);
                return new(Error:FormatHttpError(code));
            }
            using var json=JsonDocument.Parse(body);
            if(json.RootElement.ValueKind==JsonValueKind.Object && json.RootElement.TryGetProperty("error",out var error) &&
                ContextExceeded(error.GetRawText()))return new(Error:ContextError());
            if(json.RootElement.ValueKind!=JsonValueKind.Object || !json.RootElement.TryGetProperty("content",out var contentArr) ||
                contentArr.ValueKind!=JsonValueKind.Array)
                return new(Error:WikiL10n.T("端点未返回有效的聊天回复。","Endpoint did not return a valid chat reply."));
            if(probe)return new(Content:"OK");
            var textParts=new List<string>();
            var calls=new List<ToolCall>();
            foreach(var block in contentArr.EnumerateArray())
            {
                if(block.ValueKind!=JsonValueKind.Object || !block.TryGetProperty("type",out var tp) || tp.ValueKind!=JsonValueKind.String)continue;
                string btype=tp.GetString()!;
                if(btype=="tool_use" && (toolChoice==null || !block.TryGetProperty("input",out var input) || input.ValueKind!=JsonValueKind.Object ||
                    !block.TryGetProperty("name",out var toolName) || toolName.ValueKind!=JsonValueKind.String ||
                    !block.TryGetProperty("id",out var callId) || callId.ValueKind!=JsonValueKind.String))
                    return new(Error:WikiL10n.T("工具调用格式无效。","Invalid tool call."));
                if(btype=="text" && block.TryGetProperty("text",out var tx) && tx.ValueKind==JsonValueKind.String)
                    textParts.Add(Redact(tx.GetString()!,secrets));
                else if(btype=="tool_use" && toolChoice!=null && block.TryGetProperty("id",out var idp) && idp.ValueKind==JsonValueKind.String &&
                    block.TryGetProperty("name",out var np) && np.ValueKind==JsonValueKind.String)
                {
                    string argsJson=block.TryGetProperty("input",out var inp)?inp.GetRawText():"{}";
                    if(calls.Count>=24 || argsJson.Length>65536 || idp.GetString()!.Length is 0 or >200 || np.GetString()!.Length is 0 or >100 || calls.Any(c=>c.Id==idp.GetString()))
                        return new(Error:WikiL10n.T("工具调用格式无效。","Invalid tool call."));
                    calls.Add(new(Redact(idp.GetString()!,secrets),Redact(np.GetString()!,secrets),Redact(argsJson,secrets)));
                }
            }
            string fullText=string.Join("\n",textParts);
            int marker=AiToolText.Find(fullText);
            if(calls.Count>0)return new(marker>=0?fullText[..marker]:fullText.Length>0?fullText:null,Calls:calls);
            if(marker>=0)return new(Error:AiToolText.Invalid,MalformedToolText:true);
            return !string.IsNullOrWhiteSpace(fullText)?new(Content:fullText):new(Error:WikiL10n.T("端点未返回有效的聊天回复。","Endpoint did not return a valid chat reply."));
        }
        catch(OperationCanceledException){return new(Error:CancelledOrTimedOut(settings,token,timeout));}
        catch(HttpRequestException){return new(Error:ConnectionError(settings));}
        catch(JsonException){return new(Error:WikiL10n.T("端点返回的 JSON 格式无效。","Endpoint returned invalid JSON."));}
        catch(FormatException){return new(Error:WikiL10n.T("请求配置格式无效。","Invalid request configuration."));}
    }

    private static bool OutputLimitError(string body)
    {
        string text=body.ToLowerInvariant();
        return (text.Contains("max_tokens") || text.Contains("max_completion_tokens") || text.Contains("max_output_tokens"))
            && new[]{"too large","too high","maximum","at most","less than","must be <","out of range","valid range","must be in","exceed","上限","不能超过"}.Any(text.Contains);
    }

    public async Task<AiConnectionTestResult> TestConnectionAsync(AiPlannerSettings settings,CancellationToken cancellationToken=default)
    {
        var clock=Stopwatch.StartNew();
        var result=await Request(settings,[new("user","Reply OK.")],true,cancellationToken).ConfigureAwait(false);
        return new(result.Error is null,clock.ElapsedMilliseconds,result.Error??WikiL10n.T("连接成功。","Connected successfully."));
    }

    public async Task<AiAssistantTurn> ChatAsync(AiPlannerSettings settings,AiContextSnapshot context,
        IReadOnlyList<AiChatMessage> messages,CancellationToken cancellationToken=default)
    {
        static AiAssistantTurn Error(string message)=>new(false,message,"",[],null);
        if(string.IsNullOrWhiteSpace(context.WorldKey) || context.WorldKey!=worldKey()) return Error("世界已切换，请重新采集存档摘要。");
        if(messages.Count==0 || messages[^1].Role!="user" ||
            messages.Any(m=>m.Role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(m.Content)))
            return Error("请提供有效的对话，并以玩家消息结束。");
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        var request=new List<AiChatMessage>{new("system",AiPromptCatalog.Build(settings,context,AiChatMode.FullK,"")),new("user","本次发送的游戏态势摘要："+JsonSerializer.Serialize(context,WikiBundles.Json))};
        request.AddRange(messages.Select(m=>m.Role=="assistant"?m with {Content=richText.CleanNarration(AiToolText.Historical(m.Content))}:m));
        var result=await Request(settings,request,false,cancellationToken).ConfigureAwait(false);
        if(result.Error!=null)return Error(result.Error);
        var answer=ParseReply(result.Content!,context.WorldKey);
        return answer with {AssistantText=richText.VerifyAttribution(answer.AssistantText,messages[^1].Content,context,null,
            messages.SkipLast(1).Where(m=>m.Role=="user").TakeLast(12).Select(m=>m.Content))};
    }

    private static TodoTask TaskFor(AiProposedGoal goal)=>new() {Title=goal.Title,Note=goal.Note,
        RequiredCount=goal.RequiredCount,Icon=goal.Icon,LinkTarget=goal.LinkTarget,TargetItemId=goal.ItemId,
        TargetModItemFullName=goal.ItemId.HasValue?goal.Icon?.ModFullName:null,TargetNpcId=goal.NpcId,
        Kind=goal.ItemId.HasValue?TodoTaskKind.CraftItem:goal.NpcId.HasValue?TodoTaskKind.DefeatBoss:
            goal.LinkTarget is null?TodoTaskKind.Custom:TodoTaskKind.VisitPage,PinnedToHud=true};

    private List<TodoSubTask> ProposalChildren(AiProposedTodo todo)
    {
        var ids=new Dictionary<string,string>();
        var result=new List<TodoSubTask>();
        foreach(var step in todo.SubTasks)
        {
            string? parent=step.ParentKey is null?null:ids.GetValueOrDefault(step.ParentKey);
            var sub=TodoService.AsSubTask(TaskFor(parser.Refresh(step))) with {ParentSubTaskId=parent,Depth=parent is null?1:step.Depth};
            ids[step.LocalKey]=sub.Id; result.Add(sub);
        }
        return result;
    }

    public AiApplyPlanResult ApplyProposal(AiPlanProposal proposal,bool createBoard,bool postTodos)
    {
        var result=ApplyComponents(proposal,createBoard,postTodos);
        if(!createBoard && !postTodos || proposal.WorldKey!=worldKey())return result;
        try {sessions.RecordApply(proposal,result);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {return result with {ErrorMessage=result.ErrorMessage+"会话中的应用记录未保存，可重试同步。"};}
        return result;
    }

    private AiApplyPlanResult ApplyComponents(AiPlanProposal proposal,bool createBoard,bool postTodos)
    {
        checkGameThread();
        var boardStatus=createBoard?AiApplyStatus.Empty:AiApplyStatus.NotRequested;
        var todoStatus=postTodos?AiApplyStatus.Empty:AiApplyStatus.NotRequested;
        if(string.IsNullOrWhiteSpace(proposal.WorldKey) || proposal.WorldKey!=worldKey() ||
            !Guid.TryParseExact(proposal.ProposalId,"N",out _))
            return new(null,null,0,0){BoardStatus=createBoard?AiApplyStatus.Failed:boardStatus,
                TodoStatus=postTodos?AiApplyStatus.Failed:todoStatus,ErrorMessage="世界或提案标识已失效，请在当前世界重新生成方案。"};
        PlannerBoard? board=null;
        int count=0;
        var errors=new List<string>();
        if(createBoard && proposal.Nodes.Count>0)
        {
            try
            {
                board=parser.BuildBoard(planner,proposal);
                boardStatus=AiApplyStatus.Applied;
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            { boardStatus=AiApplyStatus.Failed; errors.Add("画板写入失败。"); }
        }
        if(postTodos && proposal.Todos.Count>0)
        {
            try
            {
                // A board Changed handler can synchronously leave the world.
                if(proposal.WorldKey!=worldKey())
                    return new(board?.Id,board?.Name,board?.Nodes.Count??0,0){BoardStatus=boardStatus,
                        TodoStatus=AiApplyStatus.Failed,ErrorMessage="世界已切换，待办仍待写入原世界。"};
                var batch=proposal.Todos.Select((t,i)=>TaskFor(parser.Refresh(t)) with {Id=$"{proposal.ProposalId}-{i}",
                    SubTasks=ProposalChildren(t)}).ToArray();
                count=todos.AppendProposalTasks(batch);
                todoStatus=AiApplyStatus.Applied;
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            { todoStatus=AiApplyStatus.Failed; errors.Add("待办写入失败。"); }
        }
        return new(board?.Id,board?.Name,board?.Nodes.Count??0,count){BoardStatus=boardStatus,TodoStatus=todoStatus,
            ErrorMessage=errors.Count==0?null:string.Concat(errors)+"可重试写入失败的部分。"};
    }
}
