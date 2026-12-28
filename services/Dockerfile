# One build for the four services and the customer page; pick one with --target payment|booking|shipment|tracking|web.
# The build runs on the builder's own CPU and produces portable .NET output, which runs on any CPU.
# So an Apple silicon Mac can build the amd64 images that AKS needs (--platform linux/amd64)
# without emulation: only the runtime stage is amd64, and it only copies files.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY services/ services/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    for s in Payment Booking Shipment Tracking Web; do \
      dotnet publish "services/$s/$s.csproj" -c Release -o "/out/$s" \
        -p:RestoreLockedMode=true -p:UseAppHost=false || exit 1; \
    done

# Chiseled image: no shell or package manager, runs as a non-root user.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
EXPOSE 8080

FROM runtime AS payment
COPY --from=build /out/Payment .
ENTRYPOINT ["dotnet", "NerdyLogistics.Payment.dll"]

FROM runtime AS booking
COPY --from=build /out/Booking .
ENTRYPOINT ["dotnet", "NerdyLogistics.Booking.dll"]

FROM runtime AS shipment
COPY --from=build /out/Shipment .
ENTRYPOINT ["dotnet", "NerdyLogistics.Shipment.dll"]

FROM runtime AS tracking
COPY --from=build /out/Tracking .
ENTRYPOINT ["dotnet", "NerdyLogistics.Tracking.dll"]

FROM runtime AS web
COPY --from=build /out/Web .
ENTRYPOINT ["dotnet", "NerdyLogistics.Web.dll"]
