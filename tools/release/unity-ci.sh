#!/usr/bin/env bash
# Builds the client on GitHub, inside the container unityci/editor (.github/workflows/release.yml).
#   unity-ci.sh StandaloneWindows64|WebGL
# Needs UNITY_LICENSE (the whole Unity_lic.ulf), UNITY_EMAIL and UNITY_PASSWORD, and HOST_USER, who shall own the files.
set -uo pipefail
target=${1:?the platform}
for name in UNITY_LICENSE UNITY_EMAIL UNITY_PASSWORD; do
  [ -n "${!name:-}" ] || { echo "::error::The secret $name is missing"; exit 1; }
done
case $target in
  StandaloneWindows64) method=Pantheon.Client.EditorTools.ProjectSetup.BuildWindows ;;
  WebGL) method=Pantheon.Client.EditorTools.WebBuild.Build
    command -v ffmpeg > /dev/null || { apt-get update -qq && apt-get install -y -qq ffmpeg > /dev/null; } || { echo "::error::No ffmpeg"; exit 1; } ;;
  *) echo "Unknown platform $target"; exit 1 ;;
esac

# The serial number inside the licence file of a free Personal licence; the first 4 bytes before it are something else.
serial=$(printf '%s' "$UNITY_LICENSE" | tr -d '\r\n' | sed -n 's/.*<DeveloperData Value="\([^"]*\)".*/\1/p' | base64 -d 2> /dev/null | tail -c +5 | tr -d '\0')
[ ${#serial} -eq 27 ] || { echo "::error::UNITY_LICENSE is not a whole Unity_lic.ulf file"; exit 1; }
echo "::add-mask::$serial"
echo "::add-mask::${serial%????}XXXX" # as Unity writes it in its log

# Unity counts computers: each run is a new one, and gives its place back at the end.
cat /proc/sys/kernel/random/uuid | tr -d '-' > /etc/machine-id
mkdir -p /var/lib/dbus && ln -sf /etc/machine-id /var/lib/dbus/machine-id
mkdir -p /blank/Assets
unity() { unity-editor -logFile /dev/stdout -quit "$@"; }
finish() {
  code=$?
  echo "::group::Giving the Unity licence back"
  unity -returnlicense -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" -projectPath /blank || echo "::warning::The licence was not given back"
  echo "::endgroup::"
  [ -z "${HOST_USER:-}" ] || chown -R "$HOST_USER" client
  exit $code
}

echo "::group::Signing in to Unity"
active=
for wait in 15 45 0; do
  if unity -serial "$serial" -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" -projectPath /blank; then active=1; break; fi
  sleep $wait
done
echo "::endgroup::"
[ -n "$active" ] || { echo "::error::Unity did not accept the licence, e-mail or password. Its answer is in the group above."; exit 1; }
trap finish EXIT

unity -projectPath client -buildTarget "$target" -executeMethod "$method" || { echo "::error::The $target build failed"; exit 1; }
