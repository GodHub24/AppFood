using System.ComponentModel.DataAnnotations;

namespace ServerFood.Options
{
    public sealed class AiProvidersOptions
    {
        public const string SectionName = "AI";

        [Required]
        public FalOptions Fal { get; init; } = new();
    }

    public sealed class FalOptions
    {
        public string ApiKey { get; init; } = string.Empty;

        [Required]
        public string QueueApiUrl { get; init; } = "https://queue.fal.run";

        [Required]
        public string RecipeModel { get; init; } = "fal-ai/any-llm";

        [Required]
        public string RecipeLlmModelName { get; init; } = "openai/gpt-4o";

        [Required]
        public string ImageModel { get; init; } = "fal-ai/nano-banana";

        [Required]
        public string VisionModel { get; init; } = "fal-ai/qwen2.5-vl-32b-instruct";

        [Range(5, 300)]
        public int RequestTimeoutSeconds { get; init; } = 90;

        [Range(100, 10_000)]
        public int PollDelayMs { get; init; } = 1200;

        [Range(256, 8192)]
        public int RecipeMaxTokens { get; init; } = 1800;
    }
}
