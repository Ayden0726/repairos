FROM node:22-bookworm-slim
WORKDIR /app
COPY package.json package-lock.json ./
COPY packages/domain packages/domain
COPY server server
COPY desktop/package.json desktop/package.json
COPY VERSION.json VERSION.json
RUN npm ci --workspace @workshop/server --include-workspace-root
ENV NODE_ENV=production
ENV HOST=0.0.0.0
ENV PORT=4781
ENV DATA_DIR=/data
EXPOSE 4781
HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=8 \
  CMD node -e "fetch('http://127.0.0.1:4781/health').then(r=>process.exit(r.ok?0:1)).catch(()=>process.exit(1))"
CMD ["npm", "run", "start", "-w", "@workshop/server"]
