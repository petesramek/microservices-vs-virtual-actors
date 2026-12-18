namespace Workbench.Contracts.Payments;

/// <summary>
/// Defines stable reasons returned for payment authorization outcomes.
/// </summary>
public static class PaymentAuthorizationReasons {
    /// <summary>Identifies a simulated payment authorization failure.</summary>
    public const string PaymentFailed = "PaymentFailed";
}
