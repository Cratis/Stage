# syntax=docker/dockerfile:1
# Stage image — a fully self-contained play sandbox bundling the Chronicle kernel and the Stage in one
# container. Storage is fully in-memory (no database is bundled), so every play session is completely
# isolated and disposable.
#
# The Stage app is a framework-dependent publish, built on the host (see .github/workflows/publish.yml or
# dockerize.sh) and only copied in here — its output is portable IL, so compiling it under QEMU emulation for
# the arm64 leg of a multi-arch image build would just waste time for no benefit.

# Build the browser frontend on the runner architecture. It is static JavaScript, so compiling it once avoids
# repeating npm and Vite under QEMU for every target image architecture.
FROM --platform=$BUILDPLATFORM node:24-alpine AS frontend
WORKDIR /frontend
COPY Source/Frontend/package.json Source/Frontend/package-lock.json ./
COPY Source/Frontend/Runtime/package.json ./Runtime/package.json
RUN npm ci
COPY Source/Frontend/ ./
# The frontend specs are type-checked by `npm run build:clean`, and sceneEnumerationNaming.spec.ts imports the checked-in
# enumeration map from Source/Conformance.Specs (three directories above Runtime/src/). Mirror that location in this stage.
COPY Source/Conformance.Specs/for_SceneEnumerationNaming/scene-model-enumerations.json /Conformance.Specs/for_SceneEnumerationNaming/scene-model-enumerations.json
COPY Source/Conformance.Specs/for_UiProfileRootVector/uiprofile-root.scene.json Source/Conformance.Specs/for_UiProfileRootVector/uiprofile-root.shells.json /Conformance.Specs/for_UiProfileRootVector/

# The PrimeUI license key - the same PRIMEUI_LICENSE GitHub secret Direct and Studio already build with,
# passed in as a build arg (see dockerize.sh and publish.yml). It only ever exists in this discarded
# `frontend` build stage, baked into Vite's `import.meta.env` at bundle time and gone from the final image -
# the multi-stage build below copies out `/frontend/dist`, not this stage's filesystem or its ARG/ENV.
# Empty by default: an unlicensed build still renders, just with PrimeReact's own "Invalid PrimeUI License"
# banner - see main.tsx.
ARG STAGE_PRIMEUI_LICENSE=""
ENV STAGE_PRIMEUI_LICENSE=$STAGE_PRIMEUI_LICENSE
RUN npm run build:clean

# Stage runs on .NET 11 while the bundled Chronicle kernel retains its .NET 10 runtime.
FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute AS stage-runtime

# The Chronicle base image is the kernel (Cratis.Chronicle.Server in /app). Storage is fully in-memory, so no
# database is required to run a play session — the container is self-contained on its own.
#
# The tag must track the Cratis.Chronicle pin in Directory.Packages.props: the kernel bundled here and the client the
# Stage is built against have to be the same version, or the two drift apart silently between releases.
# Keep the DEVELOPMENT kernel flavor and its shell/apt/tini runtime; the bare-version image is chiseled.
# Verification/verify-runtime-compatibility.py enforces the release version and required development flavor.
FROM cratis/chronicle:19.275.2-development

# Merge the .NET 11 runtime and host into the existing installation without removing .NET 10.
COPY --from=stage-runtime /usr/share/dotnet/ /usr/share/dotnet/

# The Chronicle base image bundles MongoDB (its default storage backend, an ~800MB install). The Stage runs
# fully in-memory, so purge it to keep the image database-free. The purge is guarded so it is a no-op on
# base-image variants that ship without MongoDB. (The base image already provides curl and netcat, which the
# entrypoint uses to wait for the Chronicle gRPC endpoint.)
RUN apt-get update \
    && (apt-get purge -y 'mongodb-org*' || true) \
    && apt-get autoremove -y \
    && rm -rf /var/lib/apt/lists/* /data/db /data/configdb

WORKDIR /stage

# Copy the prebuilt Stage application and the Scene.React browser bundle.
COPY Source/Host/out ./
COPY --from=frontend /frontend/dist ./wwwroot

# Create the directory the Screenplay .play files are provided in. /eventmodel is plain so the model can be
# injected through the container archive API as well as bind-mounted. A warm Stage writes the handed model here, so
# the directory is writable for whichever user the sandbox runs as; the sticky bit keeps users from removing each
# other's files, as in /tmp. Published mode reads its model from the application package, never from here.
RUN mkdir -p /eventmodel && chmod 1777 /eventmodel

# Copy Stage-specific configuration
COPY Source/Host/appsettings.Docker.json /stage/appsettings.Docker.json
COPY Source/Host/appsettings.Published.json /stage/appsettings.Published.json
COPY Source/Host/entrypoint-stage.sh /stage/entrypoint-stage.sh
COPY Source/Host/entrypoint-published.sh /stage/entrypoint-published.sh
RUN chmod +x /stage/entrypoint-stage.sh /stage/entrypoint-published.sh

# 9090 is the Stage API. 35000 is the Chronicle kernel's single HTTP endpoint — gRPC (HTTP/2) plus the Chronicle
# Workbench, its API and OAuth (HTTP/1.1, TLS) — so a play session can be inspected in the Workbench. Those two are
# all a caller needs; the kernel's remaining ports (Orleans clustering) stay internal.
# Published mode: 35000 must stay internal to the pod (no Service port; enforce NetworkPolicy).
EXPOSE 9090 35000

# Override the entrypoint to run both Chronicle and Stage. A container started with Stage__Mode=Published (the
# application images built by `export` do) is handed on to entrypoint-published.sh by the same entrypoint.
ENTRYPOINT ["/usr/bin/tini", "--", "/bin/bash", "/stage/entrypoint-stage.sh"]
