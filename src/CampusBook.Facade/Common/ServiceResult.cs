namespace CampusBook.Facade.Common;

public class ServiceResult
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }

    public static ServiceResult Ok() => new() { Success = true };
    public static ServiceResult Fail(string error) => new() { Success = false, ErrorMessage = error };
}

public class ServiceResult<T> : ServiceResult
{
    public T? Data { get; set; }
    public bool IsAccountRestricted { get; set; }
    public string? RestrictionReason { get; set; }

    public static ServiceResult<T> Ok(T data) => new() { Success = true, Data = data };
    public static new ServiceResult<T> Fail(string error) => new() { Success = false, ErrorMessage = error };
    public static ServiceResult<T> FailRestricted(string error, string? reason) => new()
    {
        Success = false,
        ErrorMessage = error,
        IsAccountRestricted = true,
        RestrictionReason = reason
    };
}

