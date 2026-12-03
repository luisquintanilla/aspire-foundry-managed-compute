#:package Aspire.Hosting.AppHost@17.0.0
#:package Aspire.Hosting.Azure@17.0.0

// Repro: when a parent Azure resource finishes provisioning, Aspire publishes Running to
// every IResourceWithParent descendant, including children that have their own Bicep
// module. The child shows Running, and WaitFor(child) releases, while the child's module
// is still deploying.
//
// Nothing billable is deployed: `parent` is an empty module and `child` is a chain of
// empty nested deployments that takes 15-20 seconds.
//
// Expected: `child` stays Starting until its own deployment finishes; `waiter` starts after that.
// Actual:   `child` is Running and `waiter` has already run as soon as `parent` finishes,
//           while `child`'s console still shows "Provisioning child..." and its
//           deployment is still running in the resource group.

using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;

var builder = DistributedApplication.CreateBuilder(args);

var parent = builder.AddBicepTemplateString("parent", """
    param location string = resourceGroup().location
    output id string = resourceGroup().id
    """);

var child = builder.AddResource(new ChildResource("child", parent.Resource))
                   .WithParameter("parentId", parent.GetOutput("id"));

builder.AddExecutable("waiter", "dotnet", ".", "--version")
       .WaitFor(child);

builder.Build().Run();

// A child with its own module, like Foundry's project and connection resources.
sealed class ChildResource(string name, AzureBicepResource parent)
    : AzureBicepResource(name, templateString: SlowTemplate), IResourceWithParent<AzureBicepResource>
{
    public AzureBicepResource Parent => parent;

    const string SlowTemplate = """
        param location string = resourceGroup().location
        param parentId string

        @batchSize(1)
        resource steps 'Microsoft.Resources/deployments@2022-09-01' = [for i in range(0, 6): {
          name: 'child-step-${i}'
          properties: {
            mode: 'Incremental'
            template: {
              '$schema': 'https://schema.management.azure.com/schemas/2019-04-01/deploymentTemplate.json#'
              contentVersion: '1.0.0.0'
              resources: []
            }
          }
        }]

        output id string = parentId
        """;
}
