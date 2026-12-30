using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed class RecipePageElement : UIElement, IReflowableElement
{
    internal const int PageSize = 12;
    private readonly IReadOnlyList<WikiRecipe> recipes;
    private readonly Func<WikiRecipe, RecipeRowElement> makeRow;
    private readonly Action onLayoutChanged;
    private readonly AdventureButton previous, next;
    private readonly List<RecipeRowElement> rows = [];
    private int page;
    private int PageCount => (recipes.Count - 1) / PageSize + 1;

    internal RecipePageElement(IReadOnlyList<WikiRecipe> recipes, Func<WikiRecipe, RecipeRowElement> makeRow, Action onLayoutChanged, int initialIndex=0)
    {
        this.recipes = recipes;
        page = Math.Clamp(initialIndex,0,recipes.Count-1) / PageSize;
        this.makeRow = makeRow;
        this.onLayoutChanged = onLayoutChanged;
        previous = new AdventureButton(WikiUi.T("上一页","Previous page"), () => SelectPage(page - 1));
        next = new AdventureButton(WikiUi.T("下一页","Next page"), () => SelectPage(page + 1));
        RebuildRows();
    }

    internal int CurrentPage => page;
    internal void RestorePage(int index)
    {
        if (index == page || index < 0 || index >= PageCount) return;
        page = index;
        RebuildRows();
    }

    private void SelectPage(int index)
    {
        if (index < 0 || index >= PageCount || index == page)
            return;
        page = index;
        RebuildRows();
        onLayoutChanged();
    }

    private void RebuildRows()
    {
        RemoveAllChildren();
        rows.Clear();
        if (page > 0) Append(previous);
        if (page + 1 < PageCount) Append(next);
        int end = Math.Min((page + 1) * PageSize, recipes.Count);
        for (int i = page * PageSize; i < end; i++)
        {
            var row = makeRow(recipes[i]);
            rows.Add(row);
            Append(row);
        }
    }

    public float Reflow(float availableWidth)
    {
        previous.Width.Set(56f, 0f);
        previous.Height.Set(22f, 0f);
        next.Left.Set(-56f, 1f);
        next.Width.Set(56f, 0f);
        next.Height.Set(22f, 0f);
        float y = 28f;
        foreach (var row in rows)
        {
            row.Top.Set(y, 0f);
            y += row.Reflow(availableWidth) + 8f;
        }
        Width.Set(availableWidth, 0f);
        Height.Set(y - 8f, 0f);
        return Height.Pixels;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        var rect = GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, $"{page + 1} / {PageCount}",
            new Rectangle(rect.X, rect.Y, rect.Width, 22), VanillaWikiTheme.TextSecondary, 0.74f);
    }
}
