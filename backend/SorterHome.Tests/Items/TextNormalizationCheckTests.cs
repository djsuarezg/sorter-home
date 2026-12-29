using System.Diagnostics;
using System.Text.Json;
using SorterHome.Api.Items;
using SorterHome.Domain.Items;
using SorterHome.Infrastructure;
using SorterHome.Tests.Api;

namespace SorterHome.Tests.Items;

/// <summary>
/// The check that stops the API when .NET cannot split the accents (invariant globalization mode or
/// no ICU). The mode of a process is fixed when it starts, so the tests simulate it with a fake
/// normalization, read the build setting from the runtimeconfig files, and start the real API in a
/// child process with the environment variable that turns the mode on.
/// </summary>
public sealed class TextNormalizationCheckTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Passes_with_the_text_normalization_of_this_process()
    {
        Assert.Equal("0065 0301", CodePoints.Of(JsText.NormalizeNfd(CodePoints.Parse("00E9"))));
        TextNormalizationCheck.EnsureAvailable();
    }

    [Fact]
    public void Throws_when_the_accents_are_kept()
    {
        // What the invariant mode does: the text comes back as it was.
        var exception = Assert.Throws<InvalidOperationException>(() => TextNormalizationCheck.EnsureAvailable(text => text));

        Assert.Equal(TextNormalizationCheck.Message, exception.Message);
    }

    [Fact]
    public void The_message_says_what_is_wrong_and_what_to_do()
    {
        Assert.Contains("search keys", TextNormalizationCheck.Message);
        Assert.Contains("invariant globalization mode", TextNormalizationCheck.Message);
        Assert.Contains("DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1", TextNormalizationCheck.Message);
        Assert.Contains("InvariantGlobalization=true", TextNormalizationCheck.Message);
        Assert.Contains("install ICU", TextNormalizationCheck.Message);
    }

    [Fact]
    public void The_build_turns_off_the_invariant_mode()
    {
        // Directory.Build.props sets InvariantGlobalization=false for every project; the SDK writes
        // it into the runtimeconfig of each program (the API and the tests, which run Program.cs).
        Assert.Equal(JsonValueKind.False, InvariantSetting("SorterHome.Api.runtimeconfig.json"));
        Assert.Equal(JsonValueKind.False, InvariantSetting("SorterHome.Tests.runtimeconfig.json"));
    }

    [Fact]
    public async Task The_api_does_not_start_in_invariant_mode()
    {
        // The environment variable wins over the build setting, so the real API started with it must
        // stop at the check. Port 0: if it ever started, it would not collide with a busy port.
        var start = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "SorterHome.Api.dll"));
        start.Environment["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1";
        start.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        // Never the developer's database, even if the check failed and the API went on.
        start.Environment[$"ConnectionStrings__{InfrastructureServices.ConnectionStringName}"] = SorterHomeApiFactory.Unused;

        using var process = Process.Start(start) ?? throw new InvalidOperationException("The API process did not start.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(Token);
            var error = process.StandardError.ReadToEndAsync(Token);

            // Generous: it normally exits in well under a second. Fail instead of hanging.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!Token.IsCancellationRequested)
            {
                Assert.Fail("The API was still running after 60 seconds in invariant mode: the check did not stop it.");
            }

            Assert.NotEqual(0, process.ExitCode);
            Assert.Contains(TextNormalizationCheck.Message, await error + await output);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    /// <summary>The kind of the value of System.Globalization.Invariant in a runtimeconfig file of the output folder.</summary>
    private static JsonValueKind InvariantSetting(string fileName)
    {
        using var runtimeConfig = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, fileName)));
        return runtimeConfig.RootElement
            .GetProperty("runtimeOptions")
            .GetProperty("configProperties")
            .GetProperty("System.Globalization.Invariant")
            .ValueKind;
    }
}
