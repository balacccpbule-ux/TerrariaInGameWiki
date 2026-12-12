using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

// A short, unqualified command may adopt the immediately preceding draft. A named target
// or extra instructions need the normal tool loop so the model can resolve the difference.
internal sealed record BoardChatRequest(bool Build,bool Tree,bool Notes,bool AllowTodos,bool AdoptDraft,bool Inspect,bool Navigate,bool EmptyBoard)
{
    private static readonly Regex PlainDraft=new(@"^(?:请|帮我|请帮我)?(?:按(?:上面|上述|这份|刚才的)方案)?(?:制作|生成|创建|建立|应用|画出|绘制)(?:这个|这份|一张|一个)?(?:规划树|规划板|画板|规划图)$");
    internal static BoardChatRequest Parse(string text)
    {
        var command=Regex.Replace(text.Trim().TrimEnd('。','！','!').ToLowerInvariant(),@"\s+","");
        bool pinyin=command.Contains("guihuashu") || command.Contains("guihuaban");
        bool tree=command.Contains("规划树") || command.Contains("合成树") || command.Contains("guihuashu");
        bool board=tree || pinyin || Regex.IsMatch(command,"规划板|规划图|画板");
        bool inspect=(board || Regex.IsMatch(command,"改到哪|没看出.{0,5}变化|gaidaonale|meikanchu")) && Regex.IsMatch(command,"为什么|为何|怎么|怎样|如何|能否先解释|是什么|改到哪|没看|看不到|gaidaonale|meikanchu|不要(?:再)?(?:建|生成|制作|修改)|先别|别改|只(?:看|查)|zenme|weishenme|meikan");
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
