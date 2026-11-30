# Fase 1: Compilación y publicación del proyecto
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copiar los archivos de solución y proyectos para restaurar dependencias
COPY RevisorCodigo.slnx ./
COPY src/Revisor.CapaDatos/Revisor.CapaDatos.csproj src/Revisor.CapaDatos/
COPY src/Revisor.CapaNegocios/Revisor.CapaNegocios.csproj src/Revisor.CapaNegocios/
COPY src/Revisor.ServicioWeb/Revisor.ServicioWeb.csproj src/Revisor.ServicioWeb/
COPY src/Revisor.Pruebas/Revisor.Pruebas.csproj src/Revisor.Pruebas/

RUN dotnet restore

# Copiar todo el código fuente restante
COPY . .
WORKDIR /src/src/Revisor.ServicioWeb
RUN dotnet publish -c Release -o /app/publish /p:UseAppHost=false

# Fase 2: Imagen final ligera para ejecución
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Revisor.ServicioWeb.dll"]
