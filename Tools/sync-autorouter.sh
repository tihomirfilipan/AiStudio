#!/bin/sh
# Copies the AutoRouter page from the Windows branch, so both programs plan alike.
set -e
cd "$(git rev-parse --show-toplevel)"
branch="${1:-origin/claude/agopengps-projekt-pi616w}"
git show "$branch:SourceCode/GPS/Tools/AutoRouter/AutoRouter.html" > Shared/AgOpenWeb.RemoteServer/wwwroot/autorouter/AutoRouter.html
