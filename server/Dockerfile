FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
COPY . ./app

WORKDIR /app
RUN dotnet restore "BudgetBoard.WebAPI/BudgetBoard.WebAPI.csproj"
ARG configuration=Release
RUN dotnet publish "BudgetBoard.WebAPI/BudgetBoard.WebAPI.csproj" -c $configuration -o /app/publish /p:UseAppHost=false --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
ARG APP_VERSION=unknown
ENV APP_VERSION=${APP_VERSION}
RUN for i in 1 2 3; do \
		apt-get update -o Acquire::ForceIPv4=true -o Acquire::Retries=3 && break; \
		if [ "$i" -eq 3 ]; then exit 1; fi; \
		sleep 2; \
	done \
	&& apt-get install -y --no-install-recommends -o Acquire::ForceIPv4=true -o Acquire::Retries=3 ca-certificates curl gnupg \
	&& . /etc/os-release \
	&& curl -4fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc \
		| gpg --dearmor -o /usr/share/keyrings/postgresql-archive-keyring.gpg \
	&& echo "deb [signed-by=/usr/share/keyrings/postgresql-archive-keyring.gpg] https://apt.postgresql.org/pub/repos/apt ${VERSION_CODENAME}-pgdg main" \
		> /etc/apt/sources.list.d/pgdg.list \
	&& apt-get update -o Acquire::ForceIPv4=true -o Acquire::Retries=3 \
	&& apt-get install -y --no-install-recommends -o Acquire::ForceIPv4=true -o Acquire::Retries=3 postgresql-client-16 \
	&& mkdir -p /var/lib/budget-board/backups \
	&& chown app:app /var/lib/budget-board/backups \
	&& chmod 700 /var/lib/budget-board/backups \
	&& rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "BudgetBoard.WebAPI.dll"]
