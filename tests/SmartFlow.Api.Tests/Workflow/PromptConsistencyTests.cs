using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SmartFlow.Api.Tests.Workflow;

/// <summary>
/// The system prompt, JSON schema and model name exist twice: in the repository files
/// (used by the evaluation) and inside the n8n workflow (used in production).
/// These tests fail as soon as the two copies drift apart, so the evaluation results
/// always describe what the workflow really does.
/// </summary>
public class PromptConsistencyTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SmartFlow.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (SmartFlow.slnx) not found.");
    }

    private static string ReadRepoFile(params string[] parts) =>
        File.ReadAllText(Path.Combine([RepoRoot, .. parts])).Replace("\r\n", "\n");

    // The JavaScript code of the "Build LLM request" node in the exported workflow.
    private static string BuildNodeCode()
    {
        var workflow = JsonNode.Parse(ReadRepoFile("n8n", "workflows", "smartflow-classify-support-request.json"))!;
        var node = workflow["nodes"]!.AsArray()
            .Single(n => n!["name"]!.GetValue<string>() == "Build LLM request");
        return node!["parameters"]!["jsCode"]!.GetValue<string>();
    }

    // Reads a "const NAME = <JSON string literal>;" line from the node code.
    private static string ReadStringConstant(string code, string name)
    {
        var match = Regex.Match(code, $@"^const {name} = (""(?:[^""\\]|\\.)*"");$", RegexOptions.Multiline);
        Assert.True(match.Success, $"const {name} not found in the workflow node.");
        return JsonSerializer.Deserialize<string>(match.Groups[1].Value)!;
    }

    [Fact]
    public void Workflow_system_prompt_matches_prompt_file()
    {
        var expected = ReadRepoFile("prompts", "classification-system-prompt.txt").Trim();

        var actual = ReadStringConstant(BuildNodeCode(), "SYSTEM_PROMPT").Replace("\r\n", "\n");

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Workflow_output_schema_matches_schema_file()
    {
        var expected = JsonNode.Parse(ReadRepoFile("prompts", "classification-output-schema.json"));

        var match = Regex.Match(BuildNodeCode(), @"^const OUTPUT_SCHEMA = (\{.*?^\});$", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(match.Success, "const OUTPUT_SCHEMA not found in the workflow node.");
        var actual = JsonNode.Parse(match.Groups[1].Value);

        Assert.True(JsonNode.DeepEquals(expected, actual), "The workflow schema differs from prompts/classification-output-schema.json.");
    }

    [Fact]
    public void Workflow_model_matches_documented_model()
    {
        var documented = Regex.Match(ReadRepoFile(".env.example"), @"^OLLAMA_MODEL=(.+)$", RegexOptions.Multiline).Groups[1].Value.Trim();

        var actual = ReadStringConstant(BuildNodeCode(), "MODEL");

        Assert.Equal(documented, actual);
    }
}
