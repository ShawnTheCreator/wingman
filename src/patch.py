import os
import re

def patch_file(filepath, classname, replacements):
    with open(filepath, 'r') as f:
        content = f.read()
    
    # Inject TelemetryService field
    if 'private readonly TelemetryService _telemetry;' not in content:
        content = re.sub(
            r'(public class ' + classname + r' : BackgroundService\s*\{)',
            r'\1\n    private readonly TelemetryService _telemetry;',
            content
        )
    
    # Inject into constructor
    if 'TelemetryService telemetry' not in content:
        content = re.sub(
            r'(public ' + classname + r'\([^)]*)\)',
            r'\1,\n        TelemetryService telemetry)',
            content
        )
        content = re.sub(
            r'(public ' + classname + r'\([^)]*\)\s*\{)',
            r'\1\n        _telemetry = telemetry;',
            content
        )

    for old, new in replacements:
        content = content.replace(old, new)

    with open(filepath, 'w') as f:
        f.write(content)

# FileWatcherService
patch_file(
    r'c:\Users\shawn\Desktop\wingman\src\Services\FileWatcherService.cs',
    'FileWatcherService',
    [
        ('if (_channelWriter.TryWrite(ev))\r\n        {', 'if (_channelWriter.TryWrite(ev))\r\n        {\r\n            _telemetry.UpdateStage(PipelineStage.Diffing, fullPath);'),
        ('if (_channelWriter.TryWrite(ev))\n        {', 'if (_channelWriter.TryWrite(ev))\n        {\n            _telemetry.UpdateStage(PipelineStage.Diffing, fullPath);')
    ]
)

# GitDiffExtractor
patch_file(
    r'c:\Users\shawn\Desktop\wingman\src\Services\GitDiffExtractor.cs',
    'GitDiffExtractor',
    [
        ('var diffResult = await Task.Run(() => ExtractDiff(fileEvent));', '_telemetry.UpdateStage(PipelineStage.Assembling, fileEvent.FilePath);\n                var diffResult = await Task.Run(() => ExtractDiff(fileEvent));')
    ]
)

# ContextAssembler
patch_file(
    r'c:\Users\shawn\Desktop\wingman\src\Services\ContextAssembler.cs',
    'ContextAssembler',
    [
        ('var payload = AssembleContext(diff);', '_telemetry.UpdateStage(PipelineStage.ApiCall, diff.FilePath);\n                var payload = AssembleContext(diff);')
    ]
)

# OpenAiClient
patch_file(
    r'c:\Users\shawn\Desktop\wingman\src\Services\OpenAiClient.cs',
    'OpenAiClient',
    [
        ('var tests = await ProcessPayloadAsync(payload, stoppingToken);', 'var sw = System.Diagnostics.Stopwatch.StartNew();\n                var tests = await ProcessPayloadAsync(payload, stoppingToken);\n                sw.Stop();\n                _telemetry.ApiDuration = sw.Elapsed;\n                _telemetry.UpdateStage(PipelineStage.Sandboxing, payload.ModifiedFile);')
    ]
)

# SandboxEngine
patch_file(
    r'c:\Users\shawn\Desktop\wingman\src\Sandbox\SandboxEngine.cs',
    'SandboxEngine',
    [
        ('var result = await ExecuteTestAsync(spec, stoppingToken);', 'var result = await ExecuteTestAsync(spec, stoppingToken);\n                    _telemetry.LastResult = result;\n                    _telemetry.UpdateStage(PipelineStage.Result, spec.Name);\n                    _telemetry.AddHistory(new TelemetrySession { Time = DateTimeOffset.Now.ToString("HH:mm:ss"), File = spec.Name, Passed = result.Passed, Details = result.Passed ? "PASS" : "FAIL" });')
    ]
)

print("Patched!")
