FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build-env
ARG TARGETARCH
ARG VERSION=0.0.0-local
WORKDIR /app

COPY UmlautAdaptarr/ ./
COPY scripts/sabnzbd-release-rename.py /scripts/sabnzbd-release-rename.py
RUN dotnet publish UmlautAdaptarr.csproj -c Release -a "$TARGETARCH" --self-contained false -p:Version="$VERSION" -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build-env /out .
ENTRYPOINT ["dotnet", "UmlautAdaptarr.dll"]
