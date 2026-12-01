# Hardened n8n image (SF-07).
# The official n8n image ships Alpine packages and an npm with known, fixable vulnerabilities.
# This image only patches them; n8n itself is unchanged. Dependabot updates both FROM lines.
# Not reproducible: "apk upgrade" installs the newest fixed packages at build time, so two builds
# of the same commit can differ. CI builds and scans this image on every pull request.

# The n8n image has no package manager (apk-tools is removed), so a static apk is borrowed
# from Alpine for the build only. It is not copied into the final image.
FROM alpine:3.24 AS apk
RUN apk add --no-cache apk-tools-static

# Docker Hub name of the official image (same digest as docker.n8n.io/n8nio/n8n:3.4.1),
# because Dependabot can look up new tags there.
FROM n8nio/n8n:3.4.1

USER root

# 1. Install the fixed Alpine packages (for example OpenSSL and libxml2) from the official
#    Alpine 3.24 repositories, checked with Alpine's signing keys.
# 2. Remove npm and npx: n8n does not use them at runtime. They are only needed to install
#    community nodes, which SmartFlow disables (N8N_COMMUNITY_PACKAGES_ENABLED=false).
#    n8n ships a second npm copy in /usr/local/lib/node_modules, which apk does not manage.
RUN --mount=type=bind,from=apk,source=/sbin/apk.static,target=/sbin/apk.static \
    --mount=type=bind,from=apk,source=/etc/apk/keys,target=/tmp/alpine-keys \
    printf '%s\n' \
        https://dl-cdn.alpinelinux.org/alpine/v3.24/main \
        https://dl-cdn.alpinelinux.org/alpine/v3.24/community > /tmp/repositories \
    && apk.static --repositories-file /tmp/repositories --keys-dir /tmp/alpine-keys --no-cache \
        upgrade \
    && apk.static --repositories-file /tmp/repositories --keys-dir /tmp/alpine-keys --no-cache \
        del npm \
    && rm -rf /usr/local/lib/node_modules/npm /usr/local/bin/npm /usr/local/bin/npx /tmp/repositories

USER node
