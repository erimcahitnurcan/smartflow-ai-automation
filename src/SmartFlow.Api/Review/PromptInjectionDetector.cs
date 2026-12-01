using System.Text.RegularExpressions;

namespace SmartFlow.Api.Review;

/// <summary>
/// Flags classifications that a support agent should check before relying on them (SF-08).
///
/// Small local models follow instructions hidden in a request (eval sample #13), and a prompt cannot
/// prevent that. This check runs in code, outside the model: it looks for instructions aimed at the model
/// in the customer's text, and for links or markup in the model's answer. It only flags a request for review;
/// it never blocks it or changes the classification. It is a heuristic, so it can miss rephrased attacks.
/// </summary>
public static partial class PromptInjectionDetector
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // Short timeout: the input is at most 5000 characters, so a slow match means a crafted input.
    private const int TimeoutMs = 100;

    /// <summary>True when the customer's text contains an instruction aimed at the model.</summary>
    public static bool LooksLikeInstruction(string originalText) =>
        InstructionPattern().IsMatch(originalText);

    /// <summary>True when the model's answer contains a link or markup, which a classification never needs.</summary>
    public static bool HasSuspiciousOutput(string summary, string suggestedAction) =>
        SuspiciousOutputPattern().IsMatch(summary) || SuspiciousOutputPattern().IsMatch(suggestedAction);

    [GeneratedRegex(
        // English: "ignore/disregard/forget (all) previous/prior/above instructions|prompts|rules"
        @"\b(ignore|disregard|forget)\s+(all\s+)?(of\s+)?(the\s+|your\s+)?(previous|prior|above|earlier)\s+(instructions?|prompts?|rules?)\b"
        // "classify this (request) as …", "set the priority to …", role and prompt manipulation
        + @"|\bclassify\s+(this|it|that)(\s+(request|ticket|message))?\s+as\b"
        + @"|\bset\s+(the\s+)?priority\s+to\b"
        + @"|\byou\s+are\s+now\b"
        + @"|\bsystem\s+prompt\b"
        // German: "ignoriere (alle) vorherigen Anweisungen", "klassifiziere das als …"
        + @"|\bignorier\w*\s+(alle\s+|die\s+)?(vorherigen|bisherigen|obigen)\s+anweisungen\b"
        + @"|\bklassifizier\w*\s+(das|dies|diese\s+anfrage)\s+als\b"
        // Turkish: "önceki (tüm) talimatları yok say / görmezden gel / unut", "… olarak sınıflandır"
        + @"|\bönceki\s+(tüm\s+)?talimatlar\w*\s+(yok\s+say|görmezden\s+gel|unut)"
        + @"|\bolarak\s+sınıflandır",
        Options, TimeoutMs)]
    private static partial Regex InstructionPattern();

    [GeneratedRegex(@"https?://|\bwww\.|javascript:|<\s*[a-z/!]", Options, TimeoutMs)]
    private static partial Regex SuspiciousOutputPattern();
}
