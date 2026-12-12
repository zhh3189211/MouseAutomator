using System.Reflection;

var asm = typeof(MouseAutomator.App.App).Assembly;
Console.WriteLine("=== Embedded resources ===");
foreach (var name in asm.GetManifestResourceNames())
{
    Console.WriteLine(name);
}

Console.WriteLine("=== Direct stream test ===");
foreach (var name in asm.GetManifestResourceNames())
{
    using var s = asm.GetManifestResourceStream(name);
    Console.WriteLine($"{name} -> {(s is null ? "NULL" : s.Length + " bytes")}");
}

Console.WriteLine("=== LocalizationService ctor ===");
try
{
    var loc = new MouseAutomator.App.Services.LocalizationService();
    Console.WriteLine("OK: " + loc["app.title"]);
}
catch (Exception ex)
{
    Console.WriteLine("FAIL: " + ex);
}
