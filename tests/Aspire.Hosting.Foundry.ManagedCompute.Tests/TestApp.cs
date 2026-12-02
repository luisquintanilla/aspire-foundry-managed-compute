using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Eventing;
using Microsoft.Extensions.DependencyInjection;

namespace Aspire.Hosting.Foundry.ManagedCompute.Tests;

internal static class TestApp
{
    public static IDistributedApplicationBuilder CreatePublishBuilder()
        => DistributedApplication.CreateBuilder(new DistributedApplicationOptions
        {
            Args = ["--operation", "publish", "--publisher", "manifest", "--output-path", Path.Combine(Path.GetTempPath(), "amc-tests", Guid.NewGuid().ToString("N"))],
            DisableDashboard = true,
        });

    public static IDistributedApplicationBuilder CreateRunBuilder()
        => DistributedApplication.CreateBuilder(new DistributedApplicationOptions { DisableDashboard = true });

    public static Task<string> GetBicepAsync(IDistributedApplicationBuilder builder, AzureBicepResource resource)
    {
        _ = builder;
        return Task.FromResult(resource.GetBicepTemplateString());
    }
}
