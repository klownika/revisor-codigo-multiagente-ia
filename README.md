# Revisor – Revisión de código con agentes de IA

Sistema que recibe código fuente y lo revisa con subagentes especializados (Calidad, Seguridad y Pruebas) coordinados por un Agente Principal. Combina análisis determinista (regex) con un LLM (Gemini). Los hallazgos se consolidan en un veredicto y quedan a la espera de una aprobación humana.

Proyecto del curso **Arquitectura y Evolución del Software** — Universidad Ricardo Palma, Escuela Profesional de Ingeniería Informática (2026-II).

## Requisitos previos

- [.NET SDK](https://dotnet.microsoft.com/download) 
- [Node.js](https://nodejs.org/) y npm
- Git
- Visual Studio (recomendado)
- Una cadena de conexión a **MongoDB Atlas**
- Una **API key de Google Gemini**

## Instalación

1. Clona el repositorio y cambia a la rama `main`:

   ```powershell
   git clone https://github.com/klownika/revisor-codigo-multiagente-ia.git
   git checkout main
   ```

2. Instala las dependencias del frontend (solo la primera vez):

   ```powershell
   cd frontend
   npm install
   cd ..
   ```

## Configuración

Antes de ejecutar el backend, debes configurar tus credenciales con `user-secrets` (no se guardan en el repositorio):

```powershell
cd src\Revisor.ServicioWeb
dotnet user-secrets set "Mongo:Conexion" "<tu-cadena-de-mongo-atlas>"
dotnet user-secrets set "Gemini:ApiKey" "<tu-api-key-gemini>"
```

Si falta algún secreto, la aplicación no arranca e indica qué falta.

## Ejecución

Necesitas **dos ventanas de PowerShell**.

**1. Backend** (desde la raíz del repositorio, en la rama `main`):

```powershell
cd src\Revisor.ServicioWeb
dotnet run
```

La API queda disponible en `http://localhost:5134` y Swagger en `http://localhost:5134/swagger`.

**2. Frontend** (en otra ventana de PowerShell, desde la raíz del repositorio):

```powershell
cd frontend
npm run dev
```

Abre en el navegador la URL que muestre la consola.

## Pruebas

```powershell
dotnet test
```

Las pruebas no requieren internet ni base de datos real.

## Integrantes

- Leiva Chavez Mauricio
- Lopez Plaz Gaby Alexandra
- Ojeda Jara Luis Alberto
- Sanabria Espinoza Hanyer Favio
- Soplin Ordoñez Keily Jhamylet
- Tito Vallejo Geyner Sayre
