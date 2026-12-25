using Stt.Backend;

namespace Stt.Tests;

public sealed class VocabularyBiasPolicyTests
{
    private sealed class FakeProcessorBuilder
    {
        public List<string> Calls { get; } = new();
    }

    [Fact]
    public void Present_bias_applies_prompt_and_carry_constant()
    {
        var builder = new FakeProcessorBuilder();

        var result = VocabularyBiasPolicy.Apply(
            builder,
            "Kubernetes, gRPC.",
            (b, prompt) =>
            {
                b.Calls.Add("prompt:" + prompt);
                return b;
            },
            (b, carry) =>
            {
                b.Calls.Add("carry:" + carry);
                return b;
            });

        Assert.Same(builder, result);
        Assert.Equal(new[] { "prompt:Kubernetes, gRPC.", "carry:True" }, builder.Calls);
        Assert.True(VocabularyBiasPolicy.CarryInitialPrompt);
    }

    [Fact]
    public void Absent_bias_runs_default_decode_without_prompt_or_carry()
    {
        var builder = new FakeProcessorBuilder();

        var result = VocabularyBiasPolicy.Apply(
            builder,
            null,
            (b, _) =>
            {
                b.Calls.Add("prompt");
                return b;
            },
            (b, _) =>
            {
                b.Calls.Add("carry");
                return b;
            });

        Assert.Same(builder, result);
        Assert.Empty(builder.Calls);
    }

    [Fact]
    public void App_does_not_truncate_vocabulary_prompt()
    {
        var longPrompt = string.Join(", ", Enumerable.Range(0, 500).Select(i => $"Term{i}")) + ".";
        Assert.True(longPrompt.Length > 1500);
        var builder = new FakeProcessorBuilder();
        string? capturedPrompt = null;
        bool? capturedCarry = null;

        VocabularyBiasPolicy.Apply(
            builder,
            longPrompt,
            (b, prompt) =>
            {
                capturedPrompt = prompt;
                return b;
            },
            (b, carry) =>
            {
                capturedCarry = carry;
                return b;
            });

        Assert.Equal(longPrompt, capturedPrompt);
        Assert.True(capturedCarry);
    }
}
