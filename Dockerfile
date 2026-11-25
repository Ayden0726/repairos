FROM node:22-bookworm-slim
WORKDIR /app
COPY package.json package-lock.json ./
COPY packages/domain packages/domain
COPY server server
COPY desktop/package.json desktop/package.json
RUN npm ci --workspace @workshop/server --include-workspace-root
ENV HOST=0.0.0.0
ENV PORT=4781
ENV DATA_DIR=/data
EXPOSE 4781
CMD ["npm", "run", "start", "-w", "@workshop/server"]
