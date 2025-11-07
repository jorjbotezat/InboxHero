# .NET 10 Upgrade Report

## Executive Summary

Successfully upgraded the InboxHero solution from .NET 9.0 to .NET 10.0 (Preview). All 9 projects in the solution have been upgraded, including necessary package updates and Dockerfile modifications.

## Project Target Framework Modifications

| Project name                                              | Old Target Framework | New Target Framework | Commits                          |
|:----------------------------------------------------------|:--------------------:|:--------------------:|----------------------------------|
| InboxHero.Shared.Kernel.csproj                            | net9.0               | net10.0              | 741b3fcf                         |
| InboxHero.Shared.csproj                                   | net9.0               | net10.0              | b5fe12d9                         |
| InboxHero.ServiceDefaults.csproj                          | net9.0               | net10.0              | 075dba68                         |
| InboxHero.Shared.Contracts.csproj                         | net9.0               | net10.0              | 1579a1fb                         |
| InboxHero.ContactManagementApi.csproj                     | net9.0               | net10.0              | b4d732fe                         |
| InboxHero.SegmentationService.csproj                      | net9.0               | net10.0              | 01f1f9e8                         |
| InboxHero.EmailTemplateService.csproj                     | net9.0               | net10.0              | a4ee5695                         |
| InboxHero.AzureFunctions.csproj                           | net9.0               | net10.0              | 327d05de                         |
| InboxHero.AppHost.csproj                                  | net9.0               | net10.0              | fe435909                         |

## NuGet Packages

| Package Name                                              | Old Version              | New Version                   | Commit ID                        |
|:----------------------------------------------------------|:------------------------:|:-----------------------------:|----------------------------------|
| Aspire.Hosting.Azure.Functions                            | 9.4.2-preview.1.25428.12 | 9.5.2-preview.1.25522.3       | fe435909                         |
| Microsoft.AspNetCore.OpenApi                              | 9.0.10                   | 10.0.0-rc.2.25502.107         | a300c2f1, 443bf5e3, edf7006a     |
| Microsoft.Azure.Functions.Worker.Extensions.CosmosDB      | 4.14.0                   | 3.0.9                         | 150d89a8                         |
| Microsoft.Azure.Functions.Worker.Sdk                      | 2.0.5                    | 2.0.6                         | 150d89a8                         |
| Microsoft.Azure.WebJobs.Core                              | 3.0.42                   | (removed)                     | 150d89a8                         |
| Microsoft.Build.Tasks.Core                                | (new)                    | 17.14.28                      | e9fdf83e                         |
| Microsoft.Build.Utilities.Core                            | (new)                    | 17.14.28                      | e9fdf83e                         |
| Microsoft.EntityFrameworkCore                             | 9.0.10                   | 10.0.0-rc.2.25502.107         | 5a5c2514, a300c2f1, 443bf5e3, edf7006a |
| Microsoft.EntityFrameworkCore.Cosmos                      | 9.0.10                   | 10.0.0-rc.2.25502.107         | 5a5c2514, a300c2f1, 443bf5e3     |
| Microsoft.EntityFrameworkCore.Design                      | 9.0.10                   | 10.0.0-rc.2.25502.107         | edf7006a                         |
| Microsoft.VisualStudio.Azure.Containers.Tools.Targets     | 1.22.1                   | (removed)                     | a300c2f1, 443bf5e3, edf7006a     |
| OpenTelemetry.Instrumentation.AspNetCore                  | 1.13.0                   | 1.14.0-rc.1                   | 35f4c93d                         |
| OpenTelemetry.Instrumentation.Http                        | 1.13.0                   | 1.14.0-rc.1                   | 35f4c93d                         |

## All Commits

| Commit ID  | Description                                                                                  |
|:-----------|:---------------------------------------------------------------------------------------------|
| 6ab4a223   | Commit upgrade plan                                                                          |
| 741b3fcf   | Update target framework to net10.0 in InboxHero.Shared.Kernel.csproj                         |
| b5fe12d9   | Update target framework to net10.0 in InboxHero.Shared.csproj                                |
| 5a5c2514   | Update EF Core packages in Directory.Packages.props                                          |
| 075dba68   | Update target framework to net10.0 in InboxHero.ServiceDefaults.csproj                       |
| 35f4c93d   | Update OpenTelemetry.AspNetCore and Http to 1.14.0-rc.1 in Directory.Packages.props          |
| 1579a1fb   | Update target framework to net10.0 in InboxHero.Shared.Contracts.csproj                      |
| b4d732fe   | Update target framework to net10.0 in InboxHero.ContactManagementApi.csproj                  |
| a300c2f1   | Update OpenApi package version and remove Azure Containers Tools (ContactManagementApi)       |
| 01f1f9e8   | Update target framework to net10.0 in SegmentationService.csproj                             |
| 443bf5e3   | Remove Azure Containers Tools package from SegmentationService.csproj                        |
| 7d719824   | Store final changes for step 'Upgrade InboxHero.SegmentationService.csproj'                  |
| a4ee5695   | Update target framework to net10.0 in EmailTemplateService.csproj                            |
| edf7006a   | Remove Azure Containers Tools reference from EmailTemplateService.csproj                     |
| e9fdf83e   | Add MSBuild Core packages to Directory.Packages.props                                        |
| 327d05de   | Update target framework and add using in AzureFunctions.csproj                               |
| 150d89a8   | Downgrade CosmosDB extension, upgrade Functions Worker SDK, and remove WebJobs.Core          |
| fe435909   | Update target framework to net10.0 in InboxHero.AppHost.csproj                               |

## Infrastructure Updates

### Docker Images

Updated all Dockerfiles to use .NET 10.0 base images:
- **Base images**: `mcr.microsoft.com/dotnet/aspnet:9.0` → `mcr.microsoft.com/dotnet/aspnet:10.0`
- **Build images**: `mcr.microsoft.com/dotnet/sdk:9.0` → `mcr.microsoft.com/dotnet/sdk:10.0`

Affected services:
- InboxHero.EmailTemplateService
- InboxHero.SegmentationService
- InboxHero.ContactManagementApi

### Build Configuration

Created `Directory.Build.props` file to centralize common build properties:
- Target framework: net10.0
- C# language version: 13.0
- Nullable reference types: enabled
- Implicit usings: enabled
- Analysis level: latest

### Package Management

Updated `Directory.Packages.props` with .NET 10-compatible package versions for centralized version management across all projects.

## Notable Changes

### Removed Packages

1. **Microsoft.Azure.WebJobs.Core** (v3.0.42)
   - Reason: Functionality now included with framework
   - Affected project: InboxHero.AzureFunctions

2. **Microsoft.VisualStudio.Azure.Containers.Tools.Targets** (v1.22.1)
   - Reason: No .NET 10-compatible version available
   - Affected projects: ContactManagementApi, SegmentationService, EmailTemplateService

### Added Packages

1. **Microsoft.Build.Tasks.Core** (v17.14.28)
2. **Microsoft.Build.Utilities.Core** (v17.14.28)
   - Reason: Required for .NET 10 build compatibility

### Downgraded Packages

1. **Microsoft.Azure.Functions.Worker.Extensions.CosmosDB**
   - Changed from v4.14.0 to v3.0.9
   - Reason: Compatibility with .NET 10 Azure Functions

## Next Steps

1. **Testing**: Run comprehensive integration and unit tests across all projects
2. **Azure Functions**: Verify Azure Functions runtime compatibility with .NET 10 in deployed environments
3. **Container Registry**: Update CI/CD pipelines to build and push Docker images with .NET 10 base images
4. **Documentation**: Update deployment documentation to reflect .NET 10 requirements
5. **Dependencies**: Monitor for stable releases of preview packages (OpenTelemetry, EF Core, etc.)
6. **Performance Testing**: Validate performance improvements in .NET 10
7. **Review Removed Packages**: Ensure no functionality was lost from removed Azure Container Tools

## Warnings and Considerations

- **.NET 10 is currently in Preview**: Not recommended for production use until official release
- **Preview packages**: Several packages are using release candidate versions (rc.2)
- **Azure Functions**: Ensure Azure Functions runtime supports .NET 10 before deployment
- **Docker images**: .NET 10 Docker images may not be production-ready

## Migration Summary

- **Total projects upgraded**: 9
- **Total commits**: 18
- **NuGet packages updated**: 10
- **NuGet packages removed**: 2
- **NuGet packages added**: 2
- **Dockerfiles updated**: 3
- **New configuration files**: 1 (Directory.Build.props)
