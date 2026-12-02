FROM node:22-alpine
WORKDIR /app
COPY tools/csv-studio/package.json ./
COPY tools/csv-studio/server/ ./server/
COPY tools/csv-studio/public/ ./public/
COPY tools/csv-studio/scripts/ ./scripts/
RUN mkdir -p /app/data
ENV CSV_STUDIO_HOST=0.0.0.0
ENV CSV_STUDIO_PORT=8790
ENV CSV_STUDIO_DATA_FILE=/app/data/local-data.json
EXPOSE 8790
HEALTHCHECK --interval=15s --timeout=3s --start-period=10s --retries=6 \
  CMD wget -qO- http://127.0.0.1:8790/health >/dev/null || exit 1
CMD ["node", "scripts/studio-server.mjs"]
