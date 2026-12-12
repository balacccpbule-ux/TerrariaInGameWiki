namespace TerrariaInGameWiki;

internal static class StageGoalActions
{
    internal static TodoTask AddTodo(StageGoalItem goal, ITodoService todos)
    {
        if (goal.BossNpcId is int npcId)
            return todos.AddBossTask(npcId, pinToHud: true);
        if (goal.TargetLink?.ItemId is int itemId)
            return todos.AddItemTask(itemId, pinToHud: true);
        return todos.AddCustomTask(goal.Title, goal.Description, goal.TargetLink, goal.Icon, pinToHud: true);
    }

    internal static PlannerNode AddPlannerNode(StageGoalItem goal, IPlannerService planner, float x, float y) =>
        planner.AddNode(goal.Title, x, y, goal.Icon, goal.TargetLink, itemId: goal.TargetLink?.ItemId,
            npcId: goal.BossNpcId, note: goal.Description);
}
