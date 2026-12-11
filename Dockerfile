FROM gcr.io/distroless/cc-debian13@sha256:7d9d37ebbddc10111351360e84442a5589abc1f08e4650936f801fb49eb42b1c

# distroless cc ships no ICU libraries
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=true

WORKDIR /usr/src/app

# Bundle App and basic config
COPY Credfeto.Nuget.Proxy.Server .
COPY appsettings.json .

# Keep the uid/gid used by earlier images so existing volumes stay writable
USER 1654:1654

# Fail the image build if the binary cannot start in this runtime base
RUN [ "/usr/src/app/Credfeto.Nuget.Proxy.Server", "--self-test" ]

EXPOSE 8080
ENTRYPOINT [ "/usr/src/app/Credfeto.Nuget.Proxy.Server" ]

# Perform a healthcheck.  note that ECS ignores this, so this is for local development
HEALTHCHECK --interval=5s --timeout=2s --retries=3 --start-period=5s CMD [ "/usr/src/app/Credfeto.Nuget.Proxy.Server", "--health-check", "http://127.0.0.1:8080/ping?source=docker" ]
