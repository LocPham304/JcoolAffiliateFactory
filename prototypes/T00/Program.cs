using System.Text;
using System.Text.Json;
using T00;

Console.OutputEncoding = Encoding.UTF8;
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
var ct = cancel.Token;

try
{
    if (args is not [var command] || command is not
        ("key" or "setup" or "test" or "status" or "demo" or "logout" or "import" or "sample"))
    {
        Console.WriteLine("T00 | Gemini | key | test | setup | status | demo | logout | import | sample");
        Console.WriteLine("Use setup on an interactive terminal. Never put a key in a command.");
        return args.Length == 0 ? 0 : 1;
    }
    if (command == "import") { ManualImport.Run(); return 0; }
    if (command == "sample") { CopyDemo.Print(CopyDemo.Fixture, offline: true); return 0; }

    var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "JcoolAffiliateFactory", "T00");
    using var vault = new Vault(directory);
    var state = vault.State;
    var clock = TimeProvider.System;
    using var provider = new GeminiProvider(vault, clock);
    var engine = new AiEngine(provider, vault, clock);
    if (command == "key" || (command == "setup" && state.ApiKey == null))
    {
        state.SetKey(ReadSecret(ct));
        vault.Save();
        Console.WriteLine("Key stored with Windows DPAPI. No model selected.");
    }

    if (command == "logout")
    {
        state.SetKey(null);
        vault.Save();
        Console.WriteLine("Local key and model removed. Revoke the key separately in AI Studio.");
    }
    if (command is "test" or "setup")
    {
        var ids = await engine.TestConnectionAsync(ct);
        Console.WriteLine("Test Connection OK. Eligible generateContent models (check Free Tier separately)");
        for (var i = 0; i < ids.Count; i++) Console.WriteLine($"{i + 1}. {ids[i]}");
        if (command == "setup")
        {
            Console.Write("Exact model ID or list number to test > ");
            var choice = Console.ReadLine();
            var id = int.TryParse(choice, out var index) && index > 0 && index <= ids.Count
                ? ids[index - 1] : ids.FirstOrDefault(x => x == choice) ?? throw new AiError("Unknown model.");
            Console.WriteLine($"Check {id} for this key's project in https://aistudio.google.com/rate-limit");
            Console.WriteLine("Enter actual positive Free tier limits as integers (K = 1000). Cancel if unsure.");
            var rpm = Number("RPM");
            var tpm = Number("Input TPM");
            var rpd = Number("RPD");
            var limits = new Limits(rpm, tpm, rpd, Number("Your daily generation cap", rpd),
                Number("Your daily token budget (include input and output)"));
            Console.Write("Confirm this is a Free Tier project and model, with quota available for the JSON test. Type FREE > ");
            await engine.SelectAsync(id, limits, Console.ReadLine() == "FREE", ct);
            Console.WriteLine("JSON test passed. Saved local model for this Pacific day.");
        }
    }
    if (command == "demo")
        CopyDemo.Print(await engine.DraftAsync(CopyDemo.Job, CopyDemo.Validate, ct), offline: false);

    var usage = state.Today(clock.GetUtcNow());
    Console.WriteLine($"Gemini | local key {(state.ApiKey == null ? "absent" : "present")} | model {state.Model?.Id ?? "unset"}");
    if (state.Model != null)
        Console.WriteLine($"Confirmed {state.Model.VerifiedOn:yyyy-MM-dd} PT | {state.Model.Limits}");
    Console.WriteLine($"{usage.Date:yyyy-MM-dd} PT | HTTP {usage.Requests} | generations {usage.Generations} | cache hits {usage.Hits}");
    Console.WriteLine($"Tokens in {usage.Input} | out {usage.Output} | thoughts {usage.Thoughts} | total {usage.Total} | reserved {usage.Reserved}");
    if (usage.Exhausted) Console.WriteLine("Quota exhausted. Paused until Pacific midnight.");
    if (state.RetryAt != null) Console.WriteLine($"Paused until {state.RetryAt:u}.");
    return 0;
}
catch (AiError e) { Console.Error.WriteLine(e.Message); }
catch (OperationCanceledException) { Console.Error.WriteLine("Cancelled."); }
catch (IOException) { Console.Error.WriteLine("Local state unavailable or locked. Close other T00 sessions."); }
catch (UnauthorizedAccessException) { Console.Error.WriteLine("Access to the local T00 state directory was denied."); }
catch (System.Security.Cryptography.CryptographicException) { Console.Error.WriteLine("DPAPI failed. Check Windows profile."); }
catch (Exception) { Console.Error.WriteLine("Operation failed. Check local state and the Gemini response format."); }
return 1;

static int Number(string name, int max = int.MaxValue)
{
    Console.Write(name + " > ");
    return int.TryParse(Console.ReadLine(), out int value) && value > 0 && value <= max
        ? value : throw new AiError("Invalid number. Operation cancelled.");
}

static string ReadSecret(CancellationToken ct)
{
    if (Console.IsInputRedirected) throw new AiError("Use an interactive Windows terminal.");
    Console.Write("Google AI Studio key (hidden, press Enter) > ");
    var value = new StringBuilder();
    while (true)
    {
        ct.ThrowIfCancellationRequested();
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Escape) throw new OperationCanceledException();
        if (key.Key == ConsoleKey.Backspace)
        {
            if (value.Length > 0) value.Length--;
            continue;
        }
        if (char.IsAsciiLetterOrDigit(key.KeyChar) || key.KeyChar is '-' or '_' or '.') value.Append(key.KeyChar);
        else throw new AiError("Invalid input. Use only the API key.");
        if (value.Length > 512) throw new AiError("Invalid key length.");
    }
    Console.WriteLine();
    if (value.Length < 16) throw new AiError("Invalid key length.");
    return value.ToString();
}
