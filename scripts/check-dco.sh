#!/usr/bin/env bash
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
#
# Checks that every commit in a range is signed off by its author.
# Usage: scripts/check-dco.sh <base> <head>
set -euo pipefail

commits=$(git rev-list --no-merges "$1..$2")
failed=0
for commit in $commits; do
  author=$(git show -s --format='%an <%ae>' "$commit")
  if git show -s --format='%(trailers:key=Signed-off-by,valueonly)' "$commit" |
      grep -Fixq -- "$author"; then
    echo "ok       $(git show -s --format='%h %s' "$commit")"
  else
    echo "MISSING  $(git show -s --format='%h %s' "$commit") (expected: Signed-off-by: $author)"
    failed=1
  fi
done
if [ "$failed" -ne 0 ]; then
  echo "Sign off with 'git commit -s'. See CONTRIBUTING.md."
fi
exit "$failed"
