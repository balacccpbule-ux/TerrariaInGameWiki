namespace TerrariaInGameWiki;

internal static class StageGoalActions
{
    internal static TodoTask AddTodo(StageGoalItem goal, ITodoService todos)
    {
        var existing=todos.GetPinnedTasks().FirstOrDefault(t=>!t.IsCompleted && t.RequiredCount==1 &&
            t.SelectedRecipe==null && t.SubTasks.Count==0 &&
            (goal.BossNpcId is int boss?t.Kind==TodoTaskKind.DefeatBoss && t.TargetNpcId==boss:
             goal.TargetLink?.ItemId is int item?t.Kind==TodoTaskKind.CraftItem && t.TargetItemId==item:
             t.Kind is TodoTaskKind.VisitPage or TodoTaskKind.Custom && t.Title==goal.Title &&
             t.Note==goal.Description && t.LinkTarget==goal.TargetLink));
        if(existing!=null)return existing;
        if (goal.BossNpcId is int npcId)
            return todos.AddBossTask(npcId, pinToHud: true);
        if (goal.TargetLink?.ItemId is int itemId)
            return todos.AddItemTask(itemId, pinToHud: true);
        return todos.AddCustomTask(goal.Title, goal.Description, goal.TargetLink, goal.Icon, pinToHud: true);
    }

    internal static PlannerNode AddPlannerNode(StageGoalItem goal, IPlannerService planner, float x, float y) =>
        planner.CurrentBoard.Nodes.FirstOrDefault(n=>n.Count==1 && n.SelectedRecipe==null &&
            n.MaterialRequirement==null && n.Title==goal.Title && n.Note==goal.Description &&
            n.NpcId==goal.BossNpcId && n.ItemId==goal.TargetLink?.ItemId && n.LinkTarget==goal.TargetLink) ??
        planner.AddNode(goal.Title, x, y, goal.Icon, goal.TargetLink, itemId: goal.TargetLink?.ItemId,
            npcId: goal.BossNpcId, note: goal.Description);
}
