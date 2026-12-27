#!/usr/bin/env bash
# Crée le fichier lu par Dalamud comme dépôt personnalisé.
# Usage : make-repo-json.sh <manifeste> <proprietaire/depot> <tag>
set -euo pipefail
url="https://github.com/$2/releases/download/$3/latest.zip"
jq --arg repo "https://github.com/$2" --arg url "$url" --arg now "$(date +%s)" \
  '[. + {RepoUrl: $repo, DownloadLinkInstall: $url, DownloadLinkUpdate: $url, DownloadLinkTesting: $url, LastUpdate: ($now | tonumber)}]' "$1"
