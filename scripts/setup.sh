#!/usr/bin/env bash
# Prépare la compilation sous Linux ou macOS : SDK .NET 10 et bibliothèques Dalamud.
# Sous Windows, XIVLauncher fournit déjà Dalamud : installer seulement le SDK .NET 10.
set -euo pipefail
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export DALAMUD_HOME="${DALAMUD_HOME:-$HOME/.dalamud-dev}"
export PATH="$DOTNET_ROOT:$PATH"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

if ! dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$tmp/dotnet-install.sh"
  bash "$tmp/dotnet-install.sh" --channel 10.0 --install-dir "$DOTNET_ROOT" >/dev/null
fi

if [ ! -f "$DALAMUD_HOME/Dalamud.dll" ] || [ "${1:-}" = "--update" ]; then
  curl -fsSL https://goatcorp.github.io/dalamud-distrib/latest.zip -o "$tmp/dalamud.zip"
  mkdir -p "$DALAMUD_HOME"
  unzip -qo "$tmp/dalamud.zip" -d "$DALAMUD_HOME"
fi

# Dans Claude Code, rend les variables disponibles pour les commandes suivantes.
if [ -n "${CLAUDE_ENV_FILE:-}" ]; then
  {
    echo "export DOTNET_ROOT=\"$DOTNET_ROOT\""
    echo "export DALAMUD_HOME=\"$DALAMUD_HOME\""
    echo "export PATH=\"$DOTNET_ROOT:\$PATH\""
  } >> "$CLAUDE_ENV_FILE"
fi
echo "Prêt : .NET $(dotnet --version), Dalamud dans $DALAMUD_HOME"
