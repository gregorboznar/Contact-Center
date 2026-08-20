#!/usr/bin/env bash
set -Eeuo pipefail

APP_DIR="/var/www/contact-center"
PROJECT_DIR="$APP_DIR/ContactCenter"
PROJECT_FILE="$PROJECT_DIR/ContactCenter.csproj"

SERVICE_NAME="contact-center"
ENV_FILE="/etc/contact-center/contact-center.env"
RECORDING_DIR="/var/spool/asterisk/monitor/contactcenter"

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

    value="${value#"${value%%[![:space:]]*}"}"
    value="${value%"${value##*[![:space:]]}"}"

    printf '%s' "$value"
}

load_env_file() {
    local line
    local key
    local value

    while IFS= read -r line || [ -n "$line" ]; do
        # Remove Windows CR
        line="${line%$'\r'}"

        # Ignore empty lines
        if [[ -z "$(trim "$line")" ]]; then
            continue
        fi

        # Ignore comments
        if [[ "$(trim "$line")" == \#* ]]; then
            continue
        fi

        # Every environment line must contain =
        if [[ "$line" != *=* ]]; then
            echo "ERROR: Invalid environment line:"
            echo "$line"
            return 1
        fi

        key="$(trim "${line%%=*}")"
        value="$(trim "${line#*=}")"

        # Environment variable names cannot contain dots, spaces, etc.
        if [[ ! "$key" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]]; then
            echo "ERROR: Invalid environment variable name:"
            echo "$key"
            return 1
        fi

        # Remove matching surrounding quotes.
        # Do not eval values because they may contain passwords/special chars.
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

    # If the new release was activated, restore the old release.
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

    # If we stopped the application, start the previous release again.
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
# ASTERISK RECORDING ACCESS
# ============================================================

echo "==> Configuring read-only recording access for www-data"

if ! command -v setfacl >/dev/null 2>&1; then
    echo "ERROR: setfacl is required to grant scoped recording access."
    echo "Install the acl package before deploying."
    false
fi

if ! sudo test -d "$RECORDING_DIR"; then
    echo "ERROR: Asterisk recording directory does not exist:"
    echo "$RECORDING_DIR"
    false
fi

sudo setfacl -m u:www-data:x /var/spool/asterisk
sudo setfacl -m u:www-data:x /var/spool/asterisk/monitor
sudo find "$RECORDING_DIR" \
    -type d \
    -exec setfacl -m u:www-data:rx {} \;
sudo find "$RECORDING_DIR" \
    -type f \
    -name '*.wav' \
    -exec setfacl -m u:www-data:r-- {} \;
sudo setfacl -m d:u:www-data:r-x "$RECORDING_DIR"

if ! sudo -u www-data test -r "$RECORDING_DIR" ||
   ! sudo -u www-data test -x "$RECORDING_DIR"; then
    echo "ERROR: www-data cannot read and traverse the recording directory:"
    echo "$RECORDING_DIR"
    false
fi

echo "==> Recording directory is readable by www-data"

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
# VERIFY CONFIGURATION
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

# ============================================================
# WAIT FOR BACKEND
# ============================================================

echo "==> Waiting for backend to become ready"

BACKEND_READY=false

for attempt in {1..30}; do

    # Check whether .NET actually crashed during startup.
    if ! sudo systemctl is-active --quiet "$SERVICE_NAME"; then
        echo "ERROR: Contact Center service stopped during startup"

        show_service_failure

        false
    fi

    # Any HTTP response means Kestrel is running.
    #
    # We intentionally do NOT use --fail here because "/" may
    # legitimately return 404. A 404 still proves that the
    # ASP.NET server is listening and responding.
    if curl \
        --silent \
        --output /dev/null \
        --connect-timeout 1 \
        --max-time 2 \
        http://127.0.0.1:5000/; then

        BACKEND_READY=true
        break
    fi

    echo "==> Backend not ready yet ($attempt/30)"

    sleep 2
done

# ============================================================
# VERIFY BACKEND
# ============================================================

if [ "$BACKEND_READY" != true ]; then
    echo "ERROR: Backend did not become ready in time"

    show_service_failure

    false
fi

echo "==> Backend is running and responding"

# ============================================================
# FINAL SERVICE CHECK
# ============================================================

if ! sudo systemctl is-active --quiet "$SERVICE_NAME"; then
    echo "ERROR: Contact Center service is no longer active"

    show_service_failure

    false
fi

echo "==> Contact Center service is healthy"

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
