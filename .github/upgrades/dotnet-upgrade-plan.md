# .NET 10 Upgrade Plan

## Execution Steps

Execute steps below sequentially one by one in the order they are listed.

1. Validate that a .NET 10.0 SDK required for this upgrade is installed on the machine and if not, help to get it installed.
2. Ensure that the SDK version specified in global.json files is compatible with the .NET 10.0 upgrade.
3. Upgrade InboxHero.Shared.Kernel.csproj
4. Upgrade InboxHero.Shared.csproj
5. Upgrade InboxHero.ServiceDefaults.csproj
6. Upgrade InboxHero.Shared.Contracts.csproj
7. Upgrade InboxHero.ContactManagementApi.csproj
8. Upgrade InboxHero.SegmentationService.csproj
9. Upgrade InboxHero.EmailTemplateService.csproj
10. Upgrade InboxHero.AzureFunctions.csproj
11. Upgrade InboxHero.AppHost.csproj

## Settings

This section contains settings and data used by execution steps.

### Aggregate NuGet packages modifications across all projects

NuGet packages used across all selected projects or their dependencies that need version update in projects that reference them.

| Package Name                                              | Current Version              | New Version                   | Description                                     |
|:----------------------------------------------------------|:----------------------------:|:-----------------------------:|:------------------------------------------------|
| Aspire.Hosting.Azure.Functions                            | 9.4.2-preview.1.25428.12     | 9.5.2-preview.1.25522.3       | Recommended for .NET 10.0                       |
| Microsoft.AspNetCore.OpenApi                              | 9.0.10                       | 10.0.0-rc.2.25502.107         | Recommended for .NET 10.0                       |
| Microsoft.Azure.Functions.Worker.Sdk                      | 2.0.5                        | 2.0.6                         | Recommended for .NET 10.0                       |
| Microsoft.Azure.WebJobs.Core                              | 3.0.42                       |                               | Package functionality included with framework   |
| Microsoft.EntityFrameworkCore                             | 9.0.10                       | 10.0.0-rc.2.25502.107         | Recommended for .NET 10.0                       |
| Microsoft.EntityFrameworkCore.Cosmos                      | 9.0.10                       | 10.0.0-rc.2.25502.107         | Recommended for .NET 10.0                       |
| Microsoft.EntityFrameworkCore.Design                      | 9.0.10                       | 10.0.0-rc.2.25502.107         | Recommended for .NET 10.0                       |
| Microsoft.VisualStudio.Azure.Containers.Tools.Targets     | 1.22.1                       |                               | No supported version found - needs investigation|
| OpenTelemetry.Instrumentation.AspNetCore                  | 1.13.0                       | 1.14.0-rc.1                   | Recommended for .NET 10.0                       |
| OpenTelemetry.Instrumentation.Http                        | 1.13.0                       | 1.14.0-rc.1                   | Recommended for .NET 10.0                       |

### Project upgrade details

This section contains details about each project upgrade and modifications that need to be done in the project.

#### InboxHero.Shared.Kernel.csproj modifications

Project properties changes:
  - Target framework should be changed from `net9.0` to `net10.0`

#### InboxHero.Shared.csproj modifications

Project properties changes:
  - Target framework should be changed from `net9.0` to `net10.0`

NuGet packages changes:
  - Microsoft.EntityFrameworkCore should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.EntityFrameworkCore.Cosmos should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)

#### InboxHero.ServiceDefaults.csproj modifications

Project properties changes:
  - Target framework should be changed from `net9.0` to `net10.0`

NuGet packages changes:
  - OpenTelemetry.Instrumentation.AspNetCore should be updated from `1.13.0` to `1.14.0-rc.1` (*recommended for .NET 10.0*)
  - OpenTelemetry.Instrumentation.Http should be updated from `1.13.0` to `1.14.0-rc.1` (*recommended for .NET 10.0*)

#### InboxHero.Shared.Contracts.csproj modifications

Project properties changes:
  - Target framework should be changed from `net9.0` to `net10.0`

#### InboxHero.ContactManagementApi.csproj modifications

Project properties changes:
  - Target framework should be changed from `net9.0` to `net10.0`

NuGet packages changes:
  - Microsoft.AspNetCore.OpenApi should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.EntityFrameworkCore should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.EntityFrameworkCore.Cosmos should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.VisualStudio.Azure.Containers.Tools.Targets from `1.22.1` - no supported version found, needs investigation

#### InboxHero.SegmentationService.csproj modifications

Project properties changes:
  - Target framework should be changed from `net9.0` to `net10.0`

NuGet packages changes:
  - Microsoft.AspNetCore.OpenApi should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.EntityFrameworkCore should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.EntityFrameworkCore.Cosmos should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.VisualStudio.Azure.Containers.Tools.Targets from `1.22.1` - no supported version found, needs investigation

#### InboxHero.EmailTemplateService.csproj modifications

Project properties changes:
  - Target framework should be changed from `net9.0` to `net10.0`

NuGet packages changes:
  - Microsoft.AspNetCore.OpenApi should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.EntityFrameworkCore should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.EntityFrameworkCore.Design should be updated from `9.0.10` to `10.0.0-rc.2.25502.107` (*recommended for .NET 10.0*)
  - Microsoft.VisualStudio.Azure.Containers.Tools.Targets from `1.22.1` - no supported version found, needs investigation

#### InboxHero.AzureFunctions.csproj modifications

Project properties changes:
  - Target framework should be changed from `net9.0` to `net10.0`

NuGet packages changes:
  - Microsoft.Azure.Functions.Worker.Sdk should be updated from `2.0.5` to `2.0.6` (*recommended for .NET 10.0*)
  - Microsoft.Azure.WebJobs.Core from `3.0.42` should be removed (*package functionality included with framework*)

#### InboxHero.AppHost.csproj modifications

Project properties changes:
  - Target framework should be changed from `net9.0` to `net10.0`

NuGet packages changes:
  - Aspire.Hosting.Azure.Functions should be updated from `9.4.2-preview.1.25428.12` to `9.5.2-preview.1.25522.3` (*recommended for .NET 10.0*)
