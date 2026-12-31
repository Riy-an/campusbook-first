namespace CampusBook.Facade.Services;

public interface IGeminiClient
{
    bool IsConfigured { get; }

    Task<string?> GenerateAsync(
        string systemInstruction,
        string userPrompt,
        bool jsonResponse,
        float temperature = 0.2f,
        CancellationToken ct = default);
}
