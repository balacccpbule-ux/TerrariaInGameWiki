namespace TerrariaInGameWiki;

public sealed record TodoTreeRow(TodoTask Task,TodoGoal Goal,int Depth,bool HasChildren)
{
    public static IEnumerable<TodoTreeRow> Visible(TodoTask task)
    {
        yield return new(task,task,0,task.SubTasks.Count!=0);
        if(task.IsCollapsed)yield break;
        int hiddenBelow=int.MaxValue;
        for(int i=0;i<task.SubTasks.Count;i++)
        {
            var sub=task.SubTasks[i];
            if(sub.Depth>hiddenBelow)continue;
            bool children=i+1<task.SubTasks.Count && task.SubTasks[i+1].Depth>sub.Depth;
            yield return new(task,sub,sub.Depth,children);
            hiddenBelow=children && sub.IsCollapsed?sub.Depth:int.MaxValue;
        }
    }
}
