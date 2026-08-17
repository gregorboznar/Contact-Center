#!/usr/bin/env bash
set -Eeuo pipefail

APP_DIR="/var/www/contact-center"
PROJECT_DIR="$APP_DIR/ContactCenter"
PROJECT_FILE="$PROJECT_DIR/ContactCenter.csproj"
SERVICE_NAME="contact-center"

CURRENT_PUBLISH="$APP_DIR/publish"
NEW_PUBLISH="$APP_DIR/publish-new"
OLD_PUBLISH="$APP_DIR/publish-old"

SERVICE_STOPPED=false
DEPLOY_SWAPPED=false

handle_failure() {
    exit_code=$?

    echo
    echo "=========================================="
    echo " DEPLOYMENT FAILED"
    echo " Exit code: $exit_code"
    echo "=========================================="
    echo

    if [ "$DEPLOY_SWAPPED" = true ] && [ -d "$OLD_PUBLISH" ]; then
        echo "==> Restoring previous backend release"

        rm -rf "$CURRENT_PUBLISH"
        mv "$OLD_PUBLISH" "$CURRENT_PUBLISH"
    fi

    if [ "$SERVICE_STOPPED" = true ]; then
        echo "==> Starting previous contact-center service"
        sudo systemctl start "$SERVICE_NAME" || true
    fi

    exit "$exit_code"
}

trap handle_failure ERR

echo
echo "=========================================="
echo " Deploying Contact Center"
echo "=========================================="
echo

cd "$APP_DIR"

# ============================================================
# GIT
# ============================================================

echo "==> Fetching latest main from origin"
git fetch origin main

echo "==> Resetting repository to origin/main"
git reset --hard origin/main

# ============================================================
# BACKEND
# ============================================================

echo "==> Restoring backend dependencies"
dotnet restore "$PROJECT_FILE"

echo "==> Removing temporary publish directory"
rm -rf "$NEW_PUBLISH"

echo "==> Publishing backend to temporary directory"
dotnet publish "$PROJECT_FILE" \
    --configuration Release \
    --output "$NEW_PUBLISH" \
    --no-restore

# ============================================================
# FRONTEND
# ============================================================

echo "==> Building frontend"
cd "$APP_DIR/frontend"

export VITE_API_BASE_URL="/api"

unset NPM_CONFIG_WORKSPACE || true
unset NPM_CONFIG_WORKSPACES || true
unset NPM_CONFIG_INCLUDE_WORKSPACE_ROOT || true

echo "==> Node version: $(node --version)"
echo "==> npm version: $(npm --version)"

npx -y npm@11.18.0 ci
npm run build

cd "$APP_DIR"

# ============================================================
# STOP APPLICATION
# ============================================================

echo "==> Stopping contact-center service"
sudo systemctl stop "$SERVICE_NAME"
SERVICE_STOPPED=true

# ============================================================
# DATABASE MIGRATIONS
# ============================================================

echo "==> Applying Entity Framework database migrations"

cd "$PROJECT_DIR"

ASPNETCORE_ENVIRONMENT=Production \
dotnet ef database update \
    --project "$PROJECT_FILE"

cd "$APP_DIR"

echo "==> Database migrations completed successfully"

# ============================================================
# BACKUP CURRENT RELEASE
# ============================================================

echo "==> Removing older backup"
rm -rf "$OLD_PUBLISH"

echo "==> Moving current release to backup"

if [ -d "$CURRENT_PUBLISH" ]; then
    mv "$CURRENT_PUBLISH" "$OLD_PUBLISH"
fi

# ============================================================
# ACTIVATE NEW RELEASE
# ============================================================

echo "==> Activating new backend release"
mv "$NEW_PUBLISH" "$CURRENT_PUBLISH"
DEPLOY_SWAPPED=true

# ============================================================
# START APPLICATION
# ============================================================

echo "==> Starting contact-center service"
sudo systemctl start "$SERVICE_NAME"

echo "==> Verifying service is running"

sleep 2

if ! sudo systemctl is-active --quiet "$SERVICE_NAME"; then
    echo "==> Service failed to start"

    sudo systemctl status "$SERVICE_NAME" \
        --no-pager \
        --full || true

    sudo journalctl \
        -u "$SERVICE_NAME" \
        -n 100 \
        --no-pager || true

    false
fi

SERVICE_STOPPED=false
DEPLOY_SWAPPED=false

# ============================================================
# NGINX
# ============================================================

echo "==> Reloading nginx"
sudo systemctl reload nginx

# ============================================================
# CLEANUP
# ============================================================

echo "==> Removing previous backend release"
rm -rf "$OLD_PUBLISH"

echo
echo "=========================================="
echo " Deploy complete"
echo "=========================================="
echo