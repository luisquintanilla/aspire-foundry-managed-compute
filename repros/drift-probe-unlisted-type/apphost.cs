#:package Aspire.Hosting.AppHost@17.0.0
#:package Aspire.Hosting.Azure@17.0.0

// Repro: the run-mode drift probe throws for a cached `id` output whose resource type
// isn't listed in the resource provider's registered types.
//
// The module deploys no resources (free). Its `id` output points at a Cognitive Services
// model deployment (`accounts/deployments`), a type that Microsoft.CognitiveServices
// doesn't list in its registered resource types. Child types such as
// `accounts/managedComputeDeployments` behave the same way.
//
// 1st `aspire run`: `probe` deploys and is Running; its outputs are cached.
// 2nd `aspire run`: `probe` is "Failed to Provision" with
//   InvalidOperationException: Invalid resource type Microsoft.CognitiveServices/accounts/deployments

var builder = DistributedApplication.CreateBuilder(args);

builder.AddBicepTemplateString("probe", """
    param location string = resourceGroup().location
    output id string = '${resourceGroup().id}/providers/Microsoft.CognitiveServices/accounts/example/deployments/example'
    """);

builder.Build().Run();
