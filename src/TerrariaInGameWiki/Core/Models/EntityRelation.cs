namespace TerrariaInGameWiki;

public enum EntityRelationKind { None, DirectIngredient, CraftingStation, ShimmerInput, DroppedBy, NpcDrop }
public sealed record EntityRelationResult(EntityRelationKind Kind,string Reason);
