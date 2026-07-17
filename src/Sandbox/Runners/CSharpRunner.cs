using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging;
using Wingman.Models;
using Wingman.Sandbox;

namespace Wingman.Sandbox.Runners;

public class CSharpRunner
{
    private readonly ILogger _logger;

    public CSharpRunner(ILogger logger)
    {
        _logger = logger;
    }

    public async Task<TestResult> RunAsync(TestSpecification spec, string workingDirectory, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var testFilePath = Path.Combine(workingDirectory, "Test.cs");
        await File.WriteAllTextAsync(testFilePath, spec.Code, cancellationToken);

        var syntaxTree = CSharpSyntaxTree.ParseText(spec.Code, cancellationToken: cancellationToken);

        var references = new List<MetadataReference>();
        try
        {
            var trustedAssemblies = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
            if (trustedAssemblies != null)
            {
                foreach (var path in trustedAssemblies.Split(Path.PathSeparator))
                {
                    if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    {
                        var name = Path.GetFileName(path);
                        if (name.StartsWith("System.") || name == "mscorlib.dll" || name == "netstandard.dll")
                        {
                            references.Add(MetadataReference.CreateFromFile(path));
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load references for CSharp compilation");
        }

        var compilation = CSharpCompilation.Create(
            "WingmanTest_" + Guid.NewGuid().ToString("N"),
            new[] { syntaxTree },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        using var ms = new MemoryStream();
        var emitResult = compilation.Emit(ms, cancellationToken: cancellationToken);

        if (!emitResult.Success)
        {
            var failures = emitResult.Diagnostics.Where(diagnostic => 
                diagnostic.IsWarningAsError || diagnostic.Severity == DiagnosticSeverity.Error);
            
            var errorMsg = string.Join("\n", failures.Select(f => f.GetMessage()));
            return new TestResult
            {
                TestName = spec.Name,
                Passed = false,
                ExecutionTime = stopwatch.Elapsed,
                ErrorMessage = "Compilation failed:\n" + errorMsg
            };
        }

        ms.Seek(0, SeekOrigin.Begin);
        var loadContext = new AssemblyLoadContext("WingmanTestContext", isCollectible: true);
        try
        {
            var assembly = loadContext.LoadFromStream(ms);
            var type = assembly.GetTypes().FirstOrDefault(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static).Any());
            
            if (type == null)
            {
                return new TestResult
                {
                    TestName = spec.Name,
                    Passed = false,
                    ExecutionTime = stopwatch.Elapsed,
                    ErrorMessage = "No public static method found to run"
                };
            }

            var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static).First();
            
            try
            {
                method.Invoke(null, null);
                return new TestResult
                {
                    TestName = spec.Name,
                    Passed = true,
                    ExecutionTime = stopwatch.Elapsed
                };
            }
            catch (TargetInvocationException tex)
            {
                return new TestResult
                {
                    TestName = spec.Name,
                    Passed = false,
                    ExecutionTime = stopwatch.Elapsed,
                    ErrorMessage = tex.InnerException?.Message ?? tex.Message,
                    StackTrace = tex.InnerException?.StackTrace
                };
            }
            catch (Exception ex)
            {
                return new TestResult
                {
                    TestName = spec.Name,
                    Passed = false,
                    ExecutionTime = stopwatch.Elapsed,
                    ErrorMessage = ex.Message,
                    StackTrace = ex.StackTrace
                };
            }
        }
        finally
        {
            loadContext.Unload();
        }
    }
}
