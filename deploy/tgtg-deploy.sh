#!/usr/bin/env bash
# Staging deploy, run by GitHub Actions (.github/workflows/deploy.yml) over SSH.
#
# Installed on the server as /usr/local/bin/tgtg-deploy and bound to the deploy key in
# /root/.ssh/authorized_keys as a forced command, so that key can run nothing else:
#   command="/usr/local/bin/tgtg-deploy",no-pty,no-port-forwarding,no-agent-forwarding,no-X11-forwarding ssh-ed25519 AAAA... github-actions-deploy
# The commit to deploy arrives as the SSH command ($SSH_ORIGINAL_COMMAND) and must be on origin/staging.
# Database migrations are applied by the API itself on startup (Database__MigrateOnStartup).
set -euo pipefail

REPO=/opt/tgtg
COMPOSE=(docker compose -f docker-compose.prod.yml --env-file .env)

exec 9>/var/lock/tgtg-deploy.lock
flock -n 9 || { echo "another deploy is running"; exit 1; }

SHA="${SSH_ORIGINAL_COMMAND:-}"
[[ "$SHA" =~ ^[0-9a-f]{40}$ ]] || { echo "expected a full commit sha, got: '$SHA'"; exit 2; }

cd "$REPO"
if [ -n "$(git status --porcelain)" ]; then
  echo "refusing to deploy: $REPO has local changes (commit them or remove them first):"
  git status --short
  exit 3
fi

git fetch --quiet origin staging
git merge-base --is-ancestor "$SHA" origin/staging || { echo "$SHA is not on origin/staging"; exit 4; }
git merge --ff-only --quiet "$SHA"
echo "checked out $(git log --oneline -1)"

cd deploy
"${COMPOSE[@]}" up -d --build --remove-orphans

status=unknown
for _ in $(seq 1 36); do
  status=$(docker inspect -f '{{.State.Health.Status}}' toogoodtogo-api-1 2>/dev/null || echo missing)
  [ "$status" = healthy ] && break
  sleep 5
done

docker logs --since 10m toogoodtogo-api-1 2>&1 | grep -E "Applying migration" || echo "no new migrations"
if [ "$status" != healthy ]; then
  echo "api is not healthy ($status), last log lines:"
  docker logs --tail 80 toogoodtogo-api-1 2>&1
  exit 5
fi

docker image prune -f >/dev/null
echo "deployed $(git -C "$REPO" rev-parse --short HEAD), api healthy"
