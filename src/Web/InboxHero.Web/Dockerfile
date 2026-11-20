# Stage 1: Build the Angular application
FROM node:20-alpine AS build

WORKDIR /app

# Copy package files
COPY package*.json ./

# Install dependencies
RUN npm ci --ignore-scripts

# Copy source code
COPY . .

# Build the application
RUN npm run build

# Stage 2: Serve with non-root nginx
FROM nginxinc/nginx-unprivileged:alpine

# Copy custom nginx configuration
COPY nginx.conf /etc/nginx/nginx.conf

# Copy built application from build stage
COPY --from=build /app/dist/inbox-hero-web/browser /usr/share/nginx/html

# Expose unprivileged port 8080
EXPOSE 8080

# Run as non-root nginx user
USER nginx

# Start nginx
CMD ["nginx", "-g", "daemon off;"]
