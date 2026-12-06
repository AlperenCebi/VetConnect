namespace VetConnect.Web.DTOs;

// Listeleme uç noktalarında aşırı büyük yanıtları önlemek ve tutarlı sayfalama
// sözleşmesi sunmak için kullanılan genel API yanıt zarfıdır.
public sealed class ApiPagedResult<T>
{
    public int Page { get; init; }

    public int PageSize { get; init; }

    public int TotalCount { get; init; }

    public IReadOnlyList<T> Items { get; init; } = [];
}
