using Orvik.Core.Models;
using Orvik.Core.Services;
using Xunit;

namespace Orvik.Tests;

public class PromptBuilderTests
{
    [Fact]
    public void SystemPrompt_ContainsPersonaMemoryAndGoals()
    {
        var persona = Persona.CreateDefault();
        var memories = new[] { new MemoryItem { Content = "Любит чёрный чай", Category = MemoryCategories.Preferences } };
        var goals = new[] { new Goal { Title = "Выучить C#", Notes = "по часу в день" } };

        var prompt = PromptBuilder.BuildSystemPrompt(persona, memories, goals, new DateTime(2026, 12, 6));

        Assert.Contains("Орвик", prompt);
        Assert.Contains("Честность", prompt);
        Assert.Contains("Любит чёрный чай", prompt);
        Assert.Contains("Выучить C#", prompt);
    }

    [Fact]
    public void BuildMessages_TrimsOldHistory_ButKeepsLastMessage()
    {
        var history = Enumerable.Range(1, 50).Select(i => new ChatMessage
        {
            Id = i, Role = i % 2 == 1 ? MessageRole.User : MessageRole.Assistant, Content = new string('x', 400) + i
        }).ToList();

        var msgs = PromptBuilder.BuildMessages("system text", history, 1024);

        Assert.Equal("system", msgs[0].Role);
        Assert.True(msgs.Count < 20);
        Assert.EndsWith("50", msgs[^1].Content);
    }

    [Fact]
    public void BuildMessages_AlwaysKeepsLastMessage_EvenIfHuge()
    {
        var history = new[] { new ChatMessage { Role = MessageRole.User, Content = new string('y', 100_000) } };
        var msgs = PromptBuilder.BuildMessages("s", history, 1024);
        Assert.Equal(2, msgs.Count);
    }
}

public class MemorySelectorTests
{
    private static MemoryItem M(string text, int importance, bool active = true) =>
        new() { Content = text, Category = "Другое", Importance = importance, IsActive = active, UpdatedAt = DateTime.UtcNow };

    [Fact]
    public void ExcludesInactive()
    {
        var result = MemorySelector.Select(new[] { M("скрыто", 3, false), M("видно", 1) }, null, 1000);
        Assert.Single(result);
        Assert.Equal("видно", result[0].Content);
    }

    [Fact]
    public void CriticalComesFirst()
    {
        var result = MemorySelector.Select(new[] { M("обычная", 1), M("критичная", 3) }, null, 1000);
        Assert.Equal("критичная", result[0].Content);
    }

    [Fact]
    public void RelevantNormalBeatsIrrelevantNormal()
    {
        var result = MemorySelector.Select(
            new[] { M("Любит футбол", 1), M("Работает программистом на python", 1) },
            "Посоветуй книгу по программированию", 1000);
        Assert.Equal("Работает программистом на python", result[0].Content);
    }

    [Fact]
    public void RespectsBudget()
    {
        var items = Enumerable.Range(0, 30).Select(i => M(new string('a', 100) + i, 1)).ToList();
        var result = MemorySelector.Select(items, null, 500);
        Assert.InRange(result.Count, 1, 5);
    }
}
