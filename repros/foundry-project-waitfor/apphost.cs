#:package Aspire.Hosting.AppHost@17.0.0
#:package Aspire.Hosting.Foundry@17.0.0-preview.1.26567.5

// Repro: when a parent Azure resource finishes provisioning, Aspire marks every
// IResourceWithParent descendant as Running, including children that have their own
// Bicep module and haven't been provisioned yet. WaitFor(child) then releases early.
//
// Stock Foundry only; no model deployments, so this costs nothing.
// Watch the dashboard: `waiter` starts while `project` is still being provisioned
// (its console log shows "Provisioning project..." after `waiter` already ran).

var builder = DistributedApplication.CreateBuilder(args);

var foundry = builder.AddFoundry("foundry");
var project = foundry.AddProject("project");

// Any resource that waits for the project shows the problem. This one just prints the time.
builder.AddExecutable("waiter", "dotnet", ".", "--version")
       .WaitFor(project);

builder.Build().Run();
