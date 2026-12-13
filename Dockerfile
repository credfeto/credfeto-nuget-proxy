FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled@sha256:84a3c075e0dac9556c0f49a46ecc196dba0289e5b29b4b2eb9a655d94495819b

WORKDIR /usr/src/app

# Bundle App and basic config
COPY Credfeto.Nuget.Proxy.Server .
COPY appsettings.json .

# Fail the image build if the binary cannot start in this runtime base
RUN [ "/usr/src/app/Credfeto.Nuget.Proxy.Server", "--self-test" ]

EXPOSE 8080
ENTRYPOINT [ "/usr/src/app/Credfeto.Nuget.Proxy.Server" ]

# Perform a healthcheck.  note that ECS ignores this, so this is for local development
HEALTHCHECK --interval=5s --timeout=2s --retries=3 --start-period=5s CMD [ "/usr/src/app/Credfeto.Nuget.Proxy.Server", "--health-check", "http://127.0.0.1:8080/ping?source=docker" ]
