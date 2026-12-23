FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ShiftWork.Api ShiftWork.Api
COPY ShiftWork.DataCopy ShiftWork.DataCopy
RUN dotnet publish ShiftWork.DataCopy -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
USER app
ENTRYPOINT ["dotnet", "ShiftWork.DataCopy.dll"]
