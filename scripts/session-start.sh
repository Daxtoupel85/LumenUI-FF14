#!/usr/bin/env bash
# Seulement dans les sessions cloud de Claude Code ; sur un PC, on ne touche à rien.
[ "${CLAUDE_CODE_REMOTE:-}" = "true" ] || exit 0
exec bash "$(dirname "$0")/setup.sh"
