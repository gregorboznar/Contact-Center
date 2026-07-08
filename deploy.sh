#!/usr/bin/env bash
set -euo pipefail

echo "==> Deploying Contact Center"
echo "==> Changing to /var/www/contact-center"
cd /var/www/contact-center

echo "==> Fetching latest main from origin"
git fetch origin main

echo "==> Resetting to origin/main"
git reset --hard origin/main

echo "==> Restoring backend dependencies"
dotnet restore ContactCenter/ContactCenter.csproj

echo "==> Publishing backend to publish/"
dotnet publish ContactCenter/ContactCenter.csproj -c Release -o publish --no-restore

echo "==> Building frontend"
cd frontend
export VITE_API_BASE_URL=/api
npm ci
npm run build

echo "==> Restarting contact-center service"
systemctl restart contact-center

echo "==> Reloading nginx"
systemctl reload nginx

echo "==> Deploy complete"
