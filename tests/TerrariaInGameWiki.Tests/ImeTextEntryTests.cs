using Xunit;

namespace TerrariaInGameWiki.Tests;

public sealed class ImeTextEntryTests
{
    [Fact] public void CandidateReturnCommitsThenASeparateReturnSubmitsJustOnce()
    {
        var state=new ImeTextEntryState();
        Assert.False(state.Consume(true,false,false));  // Candidate list or preedit visible.
        Assert.False(state.Consume(false,true,true));  // The candidate closes before the draw.
        Assert.False(state.Consume(false,true,true));  // OS key repeat.
        Assert.False(state.Consume(false,false,false));
        Assert.True(state.Consume(false,true,true));
        Assert.False(state.Consume(false,true,true));
    }

    [Fact] public void SpaceOrDigitSelectionDoesNotSubmitAndQuickCommitIsNotMistakenForSend()
    {
        var state=new ImeTextEntryState();
        Assert.False(state.Consume(true,false,false));Assert.False(state.Consume(false,false,false));
        Assert.True(state.Consume(false,true,true));state.Reset();
        Assert.True(ImeTextEntryState.CommittedNonAscii("查","查背包"));
        Assert.False(state.Consume(false,true,true,true));
        Assert.False(state.Consume(false,false,false));Assert.True(state.Consume(false,true,true));
        Assert.False(ImeTextEntryState.CommittedNonAscii("背包","背包abc"));
    }

    [Fact] public void RawEnterWhileImeConsumesItCannotSendAndFocusCanBeReused()
    {
        var state=new ImeTextEntryState();
        Assert.False(state.Consume(false,false,true));
        Assert.False(state.Consume(true,true,true));
        state.Reset();
        Assert.False(state.WasEditing);Assert.True(state.Consume(false,true,true));
    }
}
