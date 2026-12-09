namespace RabbitMqMessaging.RoutingKeys;

// Routing keys on the MusicCatalog exchange. Format: <context>.<aggregate>.<event>, so consumers
// can bind with wildcards such as "music-catalog.release.#".
public static class MusicCatalogRoutingKeys
{
    public const string ReleaseSubmittedToQc = "music-catalog.release.submitted-to-qc";
    public const string ReleaseWithdrawnFromQc = "music-catalog.release.withdrawn-from-qc";
}
