# One image for both services (docs/15-multiplayer.md). As it is it runs the platform; with the start command
#   dotnet match-server/Pantheon.Server.dll --host
# it is a game host. On a single machine the platform can also start each match as a process beside itself.
# Build from the repo's root: docker build -f deploy/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY sim/Pantheon.Sim sim/Pantheon.Sim
COPY server server
COPY data data
RUN dotnet publish server/Pantheon.Platform -c Release -o /out \
 && dotnet publish server/Pantheon.Server -c Release -o /out/match-server \
 && cp -r data /out/data

# .NET 10 gets security updates until November 2028.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
# No VOLUME here: Railway refuses it. Compose and Railway mount /state themselves.
RUN mkdir /state && chown app:app /state && chmod 700 /state
USER app
ENV DOTNET_EnableDiagnostics=0 \
    Platform__Bind=0.0.0.0 \
    Platform__MatchBind=0.0.0.0 \
    Platform__StateDir=/state \
    Host__Bind=0.0.0.0
CMD ["dotnet", "Pantheon.Platform.dll"]
