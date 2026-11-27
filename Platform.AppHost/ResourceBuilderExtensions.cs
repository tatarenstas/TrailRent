using System.Text.RegularExpressions;

namespace TrailRent.AppHost;

internal static partial class ResourceBuilderExtensions
{
    /// <summary>
    /// WithReference(database) injects ConnectionStrings__X and, since Aspire 9.4, also X_HOST, X_PORT, X_USERNAME,
    /// X_PASSWORD, X_URI, X_JDBCCONNECTIONSTRING, X_DATABASENAME. TrailRent services read only ConnectionStrings__X,
    /// so the extra variables are removed: every password then appears once per service, not six times, and the
    /// manifest stays readable by aspirate 8.0.7 (the last aspirate that runs on .NET 8), which does not know the
    /// newer "{resource.bindings.tcp.scheme}" expression used in X_URI.
    /// Service-endpoint variables (services__catalog-api__http__0, CATALOG_API_HTTP) are kept.
    /// </summary>
    public static IResourceBuilder<T> WithConnectionStringsOnly<T>(this IResourceBuilder<T> builder) where T : IResourceWithEnvironment =>
        builder.WithEnvironment(context =>
        {
            foreach (var key in context.EnvironmentVariables.Keys.Where(k => ConnectionProperty().IsMatch(k)).ToList())
                context.EnvironmentVariables.Remove(key);
        });

    [GeneratedRegex("^[A-Z0-9_]+_(HOST|PORT|USERNAME|PASSWORD|URI|JDBCCONNECTIONSTRING|DATABASENAME)$")]
    private static partial Regex ConnectionProperty();
}
