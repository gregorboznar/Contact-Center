#!/usr/bin/env bash
set -Eeuo pipefail

APP_DIR="/var/www/contact-center"
PROJECT_DIR="$APP_DIR/ContactCenter"
PROJECT_FILE="$PROJECT_DIR/ContactCenter.csproj"

SERVICE_NAME="contact-center"
ENV_FILE="/etc/contact-center/contact-center.env"

CURRENT_PUBLISH="$APP_DIR/publish"
NEW_PUBLISH="$APP_DIR/publish-new"
OLD_PUBLISH="$APP_DIR/publish-old"

SERVICE_STOPPED=false
DEPLOY_SWAPPED=false

# ============================================================
# HELPERS
# ============================================================

trim() {
    local value="$1"

    # Remove leading whitespace
    value="${value#"${value%%[![:space:]]*}"}"

    # Remove trailing whitespace
    value="${value%"${value##*[![:space:]]}"}"

    printf '%s' "$value"
}

load_env_file() {
    local line
    local key
    local value

    while IFS= read -r line || [ -n "$line" ]; do
        # Remove Windows CR if present
        line="${line%$'\r'}"

        # Ignore empty lines
        if [[ -z "$(trim "$line")" ]]; then
            continue
        fi

        # Ignore comments
        if [[ "$(trim "$line")" == \#* ]]; then
            continue
        fi

        if [[ "$line" != *=* ]]; then
            echo "ERROR: Invalid environment line:"
            echo "$line"
            return 1
        fi

        key="$(trim "${line%%=*}")"
        value="$(trim "${line#*=}")"

        # Validate environment variable name
        if [[ ! "$key" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]]; then
            echo "ERROR: Invalid environment variable name:"
            echo "$key"
            return 1
        fi

        # Remove matching surrounding quotes.
        # We intentionally do NOT eval the value.
        if [[ ${#value} -ge 2 ]]; then
            if [[ "${value:0:1}" == '"' && "${value: -1}" == '"' ]]; then
                value="${value:1:${#value}-2}"
            elif [[ "${value:0:1}" == "'" && "${value: -1}" == "'" ]]; then
                value="${value:1:${#value}-2}"
            fi
        fi

        export "$key=$value"
    done
}

show_service_failure() {
    echo
    echo "==> Contact Center service status"

    sudo systemctl status "$SERVICE_NAME" \
        --no-pager \
        --full || true

    echo
    echo "==> Last Contact Center logs"

    sudo journalctl \
        -u "$SERVICE_NAME" \
        -n 100 \
        --no-pager || true
}

handle_failure() {
    exit_code=$?

    echo
    echo "=========================================="
    echo " DEPLOYMENT FAILED"
    echo " Exit code: $exit_code"
    echo "=========================================="
    echo

    # If the new release was already activated,
    # restore the previous publish directory.
    if [ "$DEPLOY_SWAPPED" = true ] && [ -d "$OLD_PUBLISH" ]; then
        echo "==> Restoring previous backend release"

        sudo systemctl stop "$SERVICE_NAME" || true

        rm -rf "$CURRENT_PUBLISH"
        mv "$OLD_PUBLISH" "$CURRENT_PUBLISH"

        echo "==> Restoring permissions on previous release"

        sudo chown -R root:www-data "$CURRENT_PUBLISH"

        sudo find "$CURRENT_PUBLISH" \
            -type d \
            -exec chmod 750 {} \;

        sudo find "$CURRENT_PUBLISH" \
            -type f \
            -exec chmod 640 {} \;
    fi

    # Restart the previous application if we stopped it.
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
# PREFLIGHT
# ============================================================

echo "==> Checking production environment file"

if ! sudo test -f "$ENV_FILE"; then
    echo "ERROR: Production environment file does not exist:"
    echo "$ENV_FILE"
    false
fi

if ! sudo -u www-data test -r "$ENV_FILE"; then
    echo "ERROR: www-data cannot read:"
    echo "$ENV_FILE"
    false
fi

echo "==> Checking systemd EnvironmentFile configuration"

if ! sudo systemctl show "$SERVICE_NAME" \
    -p EnvironmentFiles \
    --value \
    | grep -Fq "$ENV_FILE"; then

    echo "ERROR: $SERVICE_NAME is not configured to use:"
    echo "$ENV_FILE"
    false
fi

# ============================================================
# GIT
# ============================================================

echo "==> Fetching latest main from origin"
git fetch origin main

echo "==> Resetting repository to origin/main"
git reset --hard origin/main

# ============================================================
# .NET TOOL MANIFEST
# ============================================================

echo "==> Checking .NET tool manifest"

if [ ! -f "$APP_DIR/dotnet-tools.json" ]; then
    echo "ERROR: dotnet-tools.json was not found:"
    echo "$APP_DIR/dotnet-tools.json"
    false
fi

echo "==> Restoring .NET tools"

cd "$APP_DIR"
dotnet tool restore

echo "==> Checking dotnet-ef"

dotnet tool run dotnet-ef --version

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
# VALIDATE NEW BACKEND
# ============================================================

echo "==> Validating published production configuration"

if [ -f "$NEW_PUBLISH/appsettings.Production.json" ]; then
    python3 -m json.tool \
        "$NEW_PUBLISH/appsettings.Production.json" \
        >/dev/null

    echo "==> appsettings.Production.json is valid"
else
    echo "==> No appsettings.Production.json found in published release"
fi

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
# LOAD PRODUCTION ENVIRONMENT
# ============================================================

echo "==> Loading production environment for deployment commands"

load_env_file < <(sudo cat "$ENV_FILE")

export ASPNETCORE_ENVIRONMENT=Production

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

# Run from APP_DIR because dotnet-tools.json is located here.
cd "$APP_DIR"

dotnet tool run dotnet-ef database update \
    --project "$PROJECT_FILE"

echo "==> Database migrations completed successfully"

# ============================================================
# BACKUP CURRENT RELEASE
# ============================================================

cd "$APP_DIR"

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
# PERMISSIONS
# ============================================================

echo "==> Setting backend ownership"

sudo chown -R root:www-data "$CURRENT_PUBLISH"

echo "==> Setting directory permissions"

sudo find "$CURRENT_PUBLISH" \
    -type d \
    -exec chmod 750 {} \;

echo "==> Setting file permissions"

sudo find "$CURRENT_PUBLISH" \
    -type f \
    -exec chmod 640 {} \;

# ============================================================
# VERIFY CONFIGURATION PERMISSIONS
# ============================================================

echo "==> Verifying appsettings permissions"

if [ -f "$CURRENT_PUBLISH/appsettings.Production.json" ]; then

    if ! sudo -u www-data test -r \
        "$CURRENT_PUBLISH/appsettings.Production.json"; then

        echo "ERROR: www-data cannot read appsettings.Production.json"
        false
    fi

    echo "==> appsettings.Production.json is readable by www-data"
fi

# ============================================================
# START APPLICATION
# ============================================================

echo "==> Starting contact-center service"

sudo systemctl start "$SERVICE_NAME"

echo "==> Waiting for backend startup"

sleep 5

# ============================================================
# VERIFY SYSTEMD
# ============================================================

echo "==> Verifying service is running"

if ! sudo systemctl is-active --quiet "$SERVICE_NAME"; then
    echo "ERROR: Contact Center service failed to stay running"

    show_service_failure

    false
fi

echo "==> Service is active"

# ============================================================
# VERIFY PORT
# ============================================================

echo "==> Checking backend port 5000"

if ! ss -lnt \
    | grep -Fq "127.0.0.1:5000"; then

    echo "ERROR: Nothing is listening on 127.0.0.1:5000"

    show_service_failure

    false
fi

echo "==> Backend is listening on port 5000"

# ============================================================
# VERIFY HTTP BACKEND
# ============================================================

echo "==> Verifying backend HTTP response"

if ! curl \
    --silent \
    --show-error \
    --output /dev/null \
    --max-time 5 \
    http://127.0.0.1:5000/; then

    echo "ERROR: Backend is listening but HTTP request failed"

    show_service_failure

    false
fi

echo "==> Backend HTTP check passed"

# Deployment is now considered successful.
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