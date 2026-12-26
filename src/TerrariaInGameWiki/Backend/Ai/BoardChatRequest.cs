using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

// A short, unqualified command may adopt the immediately preceding draft. A named target
// or extra instructions need the normal tool loop so the model can resolve the difference.
internal sealed record BoardChatRequest(bool Build,bool Tree,bool Notes,bool AllowTodos,bool AdoptDraft,bool Inspect,bool Navigate,bool EmptyBoard)
{
    private static readonly Regex PlainDraft=new(@"^(?:请|帮我|请帮我)?(?:按(?:上面|上述|这份|刚才的)方案)?(?:制作|生成|创建|建立|应用|画出|绘制)(?:这个|这份|一张|一个)?(?:规划树|规划板|画板|规划图)$");
    // Check the original wording before whitespace is removed. Even when a provider
    // returns a write call, a request to inspect must never authorize that call.
    private static bool ReadOnly(string text)
    {
        string q=Regex.Replace(text.ToLowerInvariant().Replace('’','\''),@"\s+"," ");
        // A quoted action in "how do I add ...?" is not a request to execute it.
        // Conversely "can you add ..." remains an ordinary action.
        const string action=@"(?:add|make|create|draw|change|move|modify|put|write|send|apply|generate|delete|remove|clear|edit|update|mark|rename|connect|save|build|switch|open|touch|alter)";
        if(Regex.IsMatch(q,@"\bread[ -]only\b|\b(?:do not|don't|never)\s+(?:actually |directly |just )?"+action+
            @"\b|\bwithout (?:editing|changing|modifying|writing|adding|creating|deleting|saving|making changes)\b|\bno changes\b|\b(?:instructions|advice) only\b"))return true;
        if(Regex.IsMatch(q,@"只读|只(?:需要|要)?(?:告诉我步骤|给(?:我)?建议|说明步骤)|只(?:看|查|说|问|解释)(?:看|下|一下)?(?:[，。！？,!?]|$)|(?:别|不要|不许|禁止|无需|不用)(?:再|去|帮我|替我|给我|直接|实际)?(?:改动|动我|做改动|做修改|写入|更改|修改|保存任何|加东西|添加任何|生成|创建|删除|清空)"))return true;
        if(Regex.IsMatch(q,@"待办|任务|规划板|规划图|画板|合成树|规划树") &&
            Regex.IsMatch(q,@"怎么|如何|怎样|有哪些|里还缺|还缺什么|只看看|只查看|只查询|只要说明"))return true;
        if(!Regex.IsMatch(q,@"\b(?:boards?|planner|to[ -]?dos?|to[ -]?do list|tasks?|task list|crafting tree|recipe tree)\b"))return false;
        if(Regex.IsMatch(q,@"\b(?:how (?:do|can|should|would) (?:i|we)|(?:show|teach|tell) me how to|explain how to|where (?:do|can|should) (?:i|we) click|what do (?:i|we) have to do to)\b"))return true;
        if(Regex.IsMatch(q,@"\b"+action+@"\b"))return false;
        return Regex.IsMatch(q,@"\b(?:inspect|explain|review|check|describe|look at|tell me|what(?:'s| is| are| did| changed)|where (?:is|are|did)|why|how (?:to|do|can))\b");
    }

    internal static BoardChatRequest Advice {get;}=new(false,false,false,false,false,true,false,false);
    internal static BoardChatRequest Parse(string text)
    {
        var command=Regex.Replace(text.Trim().TrimEnd('。','！','!').ToLowerInvariant(),@"\s+","");
        bool pinyin=command.Contains("guihuashu") || command.Contains("guihuaban");
        bool tree=command.Contains("规划树") || command.Contains("合成树") || command.Contains("guihuashu");
        bool board=tree || pinyin || Regex.IsMatch(command,"规划板|规划图|画板");
        bool inspect=ReadOnly(text) || (board || Regex.IsMatch(command,"改到哪|没看出.{0,5}变化|gaidaonale|meikanchu")) && Regex.IsMatch(command,"为什么|为何|怎么|怎样|如何|能否先解释|是什么|改到哪|没看|看不到|gaidaonale|meikanchu|不要(?:再)?(?:建|生成|制作|修改)|先别|别改|只(?:看|查)|zenme|weishenme|meikan");
        bool generate=Regex.IsMatch(command,"制作|生成|创建|建立|新建|绘制|画出|应用|建板|做一|做个|做张|建个|建一|zhizuo|shengcheng|chuangjian");
        bool build=board && !inspect && (generate || Regex.IsMatch(command,"加到|加个|加上|放到|写到|写入|写好|补上|添加|修改|更新|xiehao"));
        bool todos=Regex.IsMatch(command,"待办|daiban") && !Regex.IsMatch(command,"不要.{0,4}待办|别.{0,3}待办|不用.{0,3}待办");
        bool adopt=build && (PlainDraft.IsMatch(command) || command is "zhizuoguihuashu" or "shengchengguihuashu" or "zhizuoguihuaban" or "shengchengguihuaban");
        bool navigate=Regex.IsMatch(command,"打开|翻开|前往|带我去|跳到|跳转|切到|进入|dakai|qianwang|tiaozhuan|open|navigate") &&
            !Regex.IsMatch(command,"不要|不用|先别|别打开|如何|怎么|为什么|不要跳|buyao");
        bool emptyBoard=Regex.IsMatch(command,"空白|空板|新建|创建.*(?:画板|规划板)$|建(?:一个|个|一张)?(?:画板|规划板)$");
        return new(build,tree && generate,Regex.IsMatch(command,"备注|beizhu"),todos,adopt,inspect,navigate,emptyBoard);
    }

    internal bool Allows(string tool)
    {
        if(tool=="open_wiki_entry")return Navigate && !Inspect;
        if(!Build && !Inspect)return true;
        if(AgentToolCatalog.IsRead(tool))return true;
        if(Inspect)return false;
        if(tool.Contains("todo"))return AllowTodos;
        return tool is "create_planner_board" or "switch_planner_board" or "rename_planner_board" or "add_planner_nodes"
            or "update_planner_node" or "connect_planner_edges" or "update_planner_edge_style" or "generate_recipe_tree_on_board"
            or "relayout_planner_board";
    }

    internal bool Satisfied(IReadOnlyList<AiBoardChange> changes)=>changes.Any(b=>
        (Tree ? b.NodeIds.Length>0 && b.EdgesChanged>0 : b.Created && EmptyBoard || b.NodeIds.Length>0 || b.EdgesChanged>0) &&
        (!Notes || b.NotesWritten>0));
}
