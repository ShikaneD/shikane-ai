FROM mcr.microsoft.com/devcontainers/dotnet:1-8.0-bookworm

# The base image ships a Yarn apt repo with an expired signing key, which breaks
# later feature installs (apt-get update fails). We don't use apt for Yarn.
RUN grep -rl "dl.yarnpkg.com" /etc/apt/sources.list.d 2>/dev/null | xargs -r rm -f
