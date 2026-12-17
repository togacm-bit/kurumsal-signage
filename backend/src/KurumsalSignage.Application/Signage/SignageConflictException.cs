namespace KurumsalSignage.Application.Signage;

/// <summary>
/// Kalıcılık katmanında eşzamanlı yazma çakışması (benzersiz sıra/PK ihlali veya serialization
/// hatası) oluştuğunda fırlatılır; servisler işlemi sınırlı sayıda yeniden dener (spec 0008).
/// </summary>
public sealed class SignageConflictException : Exception
{
    public SignageConflictException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
