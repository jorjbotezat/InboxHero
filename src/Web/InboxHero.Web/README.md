# InboxHero Web

This is the Angular frontend for InboxHero - an email marketing platform.

## Development

### Prerequisites
- Node.js 20+
- npm

### Setup

```bash
cd src/Web/InboxHero.Web
npm install
```

### Run Development Server (Standalone)

```bash
npm start
```

Navigate to `http://localhost:4200/`. The application will automatically reload if you change any of the source files.

### Run with .NET Aspire (Recommended)

The Angular app is integrated with .NET Aspire and will start automatically when you run the AppHost:

```bash
cd src/Aspire/InboxHero.AppHost
dotnet run
```

This will start:
- All backend services (Contact Management, Segmentation, Templates, Campaigns)
- API Gateway
- **InboxHero Web (Angular)** on port 4200
- Supporting infrastructure (CosmosDB, SQL Server, Kafka, Elasticsearch)

### Build

```bash
npm run build
```

The build artifacts will be stored in the `dist/` directory.

## Architecture

This project follows:
- **DDD (Domain-Driven Design)** principles with feature-based organization
- **Vertical Slice Architecture** - each feature contains its own components, services, and models
- **Angular Material** for UI components
- **Standalone Components** (Angular 19+)
- **Signals** for reactive state management

### Project Structure

```
src/app/
??? core/                  # Core infrastructure
?   ??? interceptors/      # HTTP interceptors
?   ??? models/            # Shared models
??? shared/                # Shared components and services
?   ??? components/        # Reusable UI components
?   ??? services/          # Shared services
??? features/              # Feature modules (vertical slices)
    ??? dashboard/
    ??? contacts/
    ??? segments/
    ??? templates/
    ??? campaigns/
    ??? settings/
```

## API Integration

The application connects to the InboxHero API Gateway which routes requests to the appropriate microservices:

- `/api/contacts` ? Contact Management Service
- `/api/segments` ? Segmentation Service  
- `/api/templates` ? Email Template Service
- `/api/campaigns` ? Campaign Service

### Development Proxy

During development, API requests are proxied to the API Gateway. Configure the proxy in `proxy.conf.json`:

```json
{
  "/api": {
    "target": "https://localhost:5001",
    "secure": false,
    "changeOrigin": true
  }
}
```

## Docker Support

Build and run as a Docker container:

```bash
docker build -t inboxhero-web .
docker run -p 80:80 -e API_GATEWAY_URL=http://api-gateway:5000 inboxhero-web
