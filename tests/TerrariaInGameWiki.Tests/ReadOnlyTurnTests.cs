using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("Just tell me what's on my planning board. Don't change anything.")]
    [InlineData("Don’t modify my board, just explain it.")]
    [InlineData("Can you explain what changed in the planner?")]
    [InlineData("What is on my to-do list?")]
    [InlineData("Can you check the board without changing it?")]
    [InlineData("I need advice only. Do not write anything.")]
    [InlineData("Read-only please. Where should I go next?")]
    [InlineData("只读模式，帮我列一下要做的事。")]
    [InlineData("这条配方只看看，不要改动。")]
    [InlineData("给我解释一下规划板，不要动我的东西。")]
    [InlineData("How do I add a torch to my board?")]
    [InlineData("Can you show me how to delete this task?")]
    [InlineData("What do I have to do to edit my to-do list?")]
    [InlineData("Do not add anything. I only want instructions.")]
    [InlineData("Don't create a task or switch my page.")]
    [InlineData("Just explain the recipe without adding anything.")]
    [InlineData("Where do I click to clear the planner?")]
    [InlineData("How can I make a board myself?")]
    [InlineData("这一步怎么加到待办？")]
    [InlineData("怎么清空任务列表？")]
    [InlineData("只要说明，别添加任何东西。")]
    [InlineData("不要帮我生成，先给我讲讲")]
    [InlineData("任务里还缺什么？")]
    [InlineData("规划板上有哪些东西？")]
    [InlineData("我想自己操作，请只告诉我步骤。")]
    [InlineData("先别加东西，列一下背包里缺什么。")]
    [InlineData("只看看待办")]
    public void ReadOnlyTurnAllowsQueriesAndBlocksOtherTools(string question)
    {
        var request=BoardChatRequest.Parse(question);
        Assert.True(request.Inspect);
        Assert.False(request.AdoptDraft);
        foreach(var spec in AgentToolCatalog.All)
            Assert.Equal(AgentToolCatalog.IsRead(spec.Name),request.Allows(spec.Name));
    }

    [Theory]
    [InlineData("Add the Work Bench and its direct ingredients to my planning board.", "generate_recipe_tree_on_board")]
    [InlineData("Clear the current board", "clear_planner_board")]
    [InlineData("Can you add a torch to my to-do list?", "create_todo_tree")]
    [InlineData("Make a new board for the bosses I haven't killed yet.", "create_planner_board")]
    [InlineData("I don't know what to do, add two tasks for me.", "create_todo_tree")]
    [InlineData("Open my wiki", "open_wiki_entry")]
    [InlineData("只要把工作台加到规划板，不用待办", "generate_recipe_tree_on_board")]
    [InlineData("Explain it, then add the workbench to my planner", "generate_recipe_tree_on_board")]
    [InlineData("I don't know how to make iron. Please add it to the planner.", "generate_recipe_tree_on_board")]
    [InlineData("Please show my wiki", "search_wiki")]
    [InlineData("Make an extra task for this item", "create_todo_tree")]
    [InlineData("把我缺的材料加到任务列表", "create_todo_tree")]
    [InlineData("别忘了帮我添加工作台", "create_todo_tree")]
    [InlineData("只需要加到待办", "create_todo_tree")]
    public void DirectActionStillWorks(string question,string tool)=>
        Assert.True(BoardChatRequest.Parse(question).Allows(tool));

    [Fact]
    public async Task ExplicitEnglishViewOnlyRequestRejectsEditsEvenIfToolTries()
    {
        int i=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++i==1?Calls(
            ("todo","create_todo_tree",new{title="unwanted"}),
            ("page","open_wiki_entry",new{page="planner"}),
            ("board","create_planner_board",new{title="unwanted"}),
            ("remove","clear_planner_board",new{})):Reply("Done checking.")));
        var answer=await ai.ChatAsync(Settings,"Just tell me what's on my board, don't change it.",AiChatMode.FullK);
        Assert.True(answer.Success);
        Assert.Single(planner.Boards);
        Assert.Empty(todos.GetTasks());
        Assert.Null(answer.Agent?.Undo);
        Assert.Empty(answer.Agent?.Confirmations??[]);
        Assert.Equal("closed",ai.Agent.GetPage().Page);
    }
}

[Collection("Isolated locale")]
public sealed class PlayerReceiptTests
{
    [Fact]
    public void LocalizeDefaultBoardOnlyAndKeepPlayerNames()
    {
        string original=WikiUi.Language;
        try
        {
            WikiUi.Apply("en");
            var receipt=new AiBoardChange("id","规划板",false,false,false,["a","b"],2,1,0);
            Assert.Contains("Planner",receipt.Describe());
            Assert.Contains("2 nodes",receipt.Describe());
            Assert.Contains("1 link",receipt.Describe());
            Assert.DoesNotContain("1 links",receipt.Describe());
            Assert.Contains("我的私人计划",(receipt with {Name="我的私人计划"}).Describe());
            WikiUi.Apply("zh");
            Assert.Contains("变更 1 条连线",receipt.Describe());
        }
        finally { WikiUi.Apply(original); }
    }
}
