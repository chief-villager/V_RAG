using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace RAG.Application.Services
{
    /// <summary>
    /// The prompt used to answer a question from retrieved sources, plus checks on the reply.
    /// Written for small local models (e.g. qwen2.5:3b), which follow a shown example and
    /// instructions placed right before the answer far better than rules at the top.
    /// </summary>
    internal static partial class AnswerPrompt
    {
        /// <summary>The exact reply the model is told to give when the sources lack the answer.</summary>
        public const string NoAnswer = "I don't know based on the loaded documents.";

        // Rules only; the sources go in the user message, next to the question.
        private const string SystemRules =
            "You answer questions using only the numbered sources provided.\n\n" +
            "Rules:\n" +
            "1. Answer in 1-3 complete sentences. A reply containing only citation numbers is not an answer.\n" +
            "2. End each sentence with the source number(s) it comes from, e.g. \"... in 2017 [2].\"\n" +
            "3. Use only facts stated in the sources. Do not expand abbreviations, add definitions " +
            "or include background knowledge that the sources do not state.\n" +
            "4. If the sources do not contain the answer, reply exactly:\n" +
            "\"" + NoAnswer + "\"";

        // Repeated at the end of the user message, closest to where the model starts writing.
        private const string FormatReminder =
            "Answer in complete sentences, ending each with its source number(s). Use only the sources above.";

        public const string RetryReminder =
            "Your reply did not answer the question. Write the answer in complete sentences, " +
            "then put the source number(s) at the end of each sentence.";

        // One worked example (made up, unrelated to any real document) to show the format.
        private const string ExampleUser =
            "Sources:\n" +
            "[1] (from bakery.txt)\n" +
            "The bakery opens at 7am on weekdays and 9am on weekends.\n\n" +
            "[2] (from bakery.txt)\n" +
            "All bread is baked on site using flour from a local mill.\n\n" +
            "Question: When does the bakery open, and where does its flour come from?\n\n" +
            FormatReminder;

        private const string ExampleAssistant =
            "The bakery opens at 7am on weekdays and 9am on weekends [1]. " +
            "Its flour comes from a local mill [2].";

        public static List<ChatMessage> Build(string question, string numberedSources) =>
        [
            new(ChatRole.System, SystemRules),
            new(ChatRole.User, ExampleUser),
            new(ChatRole.Assistant, ExampleAssistant),
            new(ChatRole.User, $"Sources:\n{numberedSources}\n\nQuestion: {question}\n\n{FormatReminder}"),
        ];

        /// <summary>True if the reply has real words once citation markers like [1] are removed.</summary>
        public static bool HasSubstance(string answer) =>
            WordRegex().Count(CitationRegex().Replace(answer, " ")) >= 3;

        /// <summary>True if the model gave the agreed "don't know" reply (possibly with extra text).</summary>
        public static bool IsNoAnswer(string answer) =>
            answer.Contains(NoAnswer.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);

        [GeneratedRegex(@"\[\s*\d+\s*\]")]
        private static partial Regex CitationRegex();

        [GeneratedRegex(@"\p{L}+")]
        private static partial Regex WordRegex();
    }
}
