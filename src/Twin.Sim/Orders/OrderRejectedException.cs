namespace Twin.Sim.Orders;

/// <summary>Thrown when an order cannot be accepted, for example an unknown unit or an off-map destination.</summary>
public sealed class OrderRejectedException : Exception
{
    /// <summary>Creates the exception.</summary>
    public OrderRejectedException()
    {
    }

    /// <summary>Creates the exception with a reason.</summary>
    public OrderRejectedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception for a rejection, with its reason and message (ADR 0020).</summary>
    public OrderRejectedException(OrderRejection rejection)
        : base((rejection ?? throw new ArgumentNullException(nameof(rejection))).Text)
    {
        Reason = rejection.Reason;
    }

    /// <summary>Creates the exception with a reason and cause.</summary>
    public OrderRejectedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Why the order was rejected, when the validator rejected it (ADR 0020); otherwise null.</summary>
    public OrderRejectionReason? Reason { get; }
}
