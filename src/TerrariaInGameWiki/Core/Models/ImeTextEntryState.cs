namespace TerrariaInGameWiki;

// Terraria collects committed WM_CHAR text separately from the IME's live composition.
// A physical Return can select a candidate without producing a submit event.
internal sealed class ImeTextEntryState
{
    internal bool WasEditing {get;private set;}
    private bool heldReturn;
    internal bool Consume(bool editing,bool nativeEnter,bool returnDown,bool committedImeText=false)
    {
        bool submit=nativeEnter && !WasEditing && !editing && !committedImeText && !heldReturn;
        heldReturn=returnDown && (heldReturn || nativeEnter || WasEditing || editing);
        WasEditing=editing;
        return submit;
    }
    internal static bool CommittedNonAscii(string before,string after)=>
        after.Length>before.Length && after.StartsWith(before,StringComparison.Ordinal) &&
        after.AsSpan(before.Length).IndexOfAnyExceptInRange((char)0,(char)127)>=0;
    internal void Reset(){WasEditing=false;heldReturn=false;}
}
