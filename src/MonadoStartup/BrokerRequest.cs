namespace Monado.Startup;

/// <summary>Approval class required before the governed broker may act on a request.</summary>
public enum ApprovalClass
{
    /// <summary>Informational; no state change requested.</summary>
    None,

    /// <summary>A single operator approval is required.</summary>
    OperatorApproval,

    /// <summary>Two distinct approvers are required.</summary>
    DualControl,
}

/// <summary>
/// The only way the startup experience expresses a desired mutation
/// (e.g. "link account for profile X"). The request carries a correlation ID,
/// an approval class, and an evidence link; it carries no credentials and the
/// factory rejects payload keys that look like secret material.
/// </summary>
public sealed record BrokerRequest
{
    private static readonly string[] ForbiddenKeyFragments =
    {
        "password", "passphrase", "secret", "token", "credential", "pin",
        "privatekey", "private_key", "apikey", "api_key", "connectionstring", "connection_string",
    };

    public required string CorrelationId { get; init; }
    public required string RequestType { get; init; }
    public required ApprovalClass ApprovalClass { get; init; }
    public required Uri EvidenceLink { get; init; }
    public IReadOnlyDictionary<string, string> Payload { get; init; } =
        new Dictionary<string, string>();

    /// <summary>
    /// Creates a validated broker request. Throws if any payload key resembles
    /// credential or secret material — this surface must never transport secrets.
    /// </summary>
    public static BrokerRequest Create(
        string correlationId,
        string requestType,
        ApprovalClass approvalClass,
        Uri evidenceLink,
        IReadOnlyDictionary<string, string>? payload = null)
    {
        ArgumentNullException.ThrowIfNull(evidenceLink);

        if (string.IsNullOrWhiteSpace(correlationId))
        {
            throw new ArgumentException("A correlation ID is required.", nameof(correlationId));
        }

        if (string.IsNullOrWhiteSpace(requestType))
        {
            throw new ArgumentException("A request type is required.", nameof(requestType));
        }

        payload ??= new Dictionary<string, string>();
        foreach (var key in payload.Keys)
        {
            var normalized = key.Replace("-", string.Empty).ToLowerInvariant();
            if (ForbiddenKeyFragments.Any(normalized.Contains))
            {
                throw new InvalidOperationException(
                    $"Payload key '{key}' resembles secret material; the startup surface must not transport credentials.");
            }
        }

        return new BrokerRequest
        {
            CorrelationId = correlationId,
            RequestType = requestType,
            ApprovalClass = approvalClass,
            EvidenceLink = evidenceLink,
            Payload = payload,
        };
    }
}
