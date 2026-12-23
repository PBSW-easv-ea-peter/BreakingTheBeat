namespace RabbitMqMessaging.RoutingKeys;

// Routing keys on the QualityControl exchange. Format: <context>.<aggregate>.<event>.
public static class QualityControlRoutingKeys
{
    public const string ReleaseApproved = "quality-control.release.approved";
    public const string ReleaseReturnedForFixes = "quality-control.release.returned-for-fixes";
}
