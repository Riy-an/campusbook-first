using CampusBook.Entities;
using CampusBook.Facade.Common;
using CampusBook.Facade.ViewModels.Payments;

namespace CampusBook.Facade.Interface;

public interface IPaymentFacade
{
    Task<ServiceResult<string>> InitiateBookPaymentAsync(int bookId, int payerId, string baseUrl);
    Task<ServiceResult<string>> InitiateRequestPaymentAsync(int requestId, int payerId, string baseUrl);
    Task<DemoGatewayViewModel?> GetDemoGatewayModelAsync(string transactionId, int userId);
    Task<ServiceResult<PaymentTransaction>> CompletePaymentSuccessAsync(string transactionId, string? validationId, string? paymentMethod, string? cardType, string? bankTranId);
    Task<ServiceResult> MarkPaymentFailedOrCancelledAsync(string transactionId, PaymentStatus newStatus);
    Task<PaymentTransaction?> GetReceiptAsync(int paymentId, int? viewerUserId, bool isAdmin);
    Task<PaymentTransaction?> GetPaidPaymentForRequestAsync(int requestId);
    Task<PaymentListViewModel> GetUserPaymentsAsync(int userId);
    Task<PaymentListViewModel> GetAllPaymentsForAdminAsync(PaymentStatus? statusFilter, string? searchTerm);
}
