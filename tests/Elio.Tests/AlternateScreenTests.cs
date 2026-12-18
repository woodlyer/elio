using Elio.Terminal;

namespace Elio.Tests;

public class AlternateScreenTests
{
    [EngineFact]
    public async Task AFullScreenProgramTakesTheAlternateScreen()
    {
        var transport = new ScriptedTransport();
        var session = new TerminalSession(transport, 20, 5);
        session.Start();

        // What vim sends when it opens, and when it closes (smcup / rmcup).
        transport.Say("\u001b[?1049h");
        await WaitFor(() => session.AlternateScreen);
        Assert.True(session.AlternateScreen, "vim's screen should be the alternate one");

        transport.Say("\u001b[?1049l");
        await WaitFor(() => !session.AlternateScreen);
        Assert.False(session.AlternateScreen);

        await session.DisposeAsync();
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++) await Task.Delay(20);
    }
}
