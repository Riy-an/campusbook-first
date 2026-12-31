using CampusBook.Facade.ViewModels.Ai;

namespace CampusBook.Facade.Interface;

public interface IAiAssistantFacade
{
    Task<BookAssistantResponse> AskBookAssistantAsync(string message, CancellationToken ct = default);
    Task<ClassificationSuggestion> SuggestClassificationAsync(ClassificationRequest request, CancellationToken ct = default);
    Task<AdminAiInsightsViewModel> GetAdminInsightsAsync(bool forceRefresh = false, CancellationToken ct = default);
}
