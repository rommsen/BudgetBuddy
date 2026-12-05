# Egress-Proxy des FinTS-Sidecars (infrastructure-wn83c, ADR 0102 Punkt 2, Nachtrag 2026-12-04).
# Basis per Digest fest, tinyproxy mit fester Version aus apk.
FROM alpine:3.25@sha256:69447917796609cfd4bc55d0e4989e311549510ca3c5ee4eb768e25dce5f78bc
RUN apk add --no-cache tinyproxy=1.11.2-r0
COPY tinyproxy.conf filter /etc/tinyproxy/
USER tinyproxy
EXPOSE 8888
HEALTHCHECK --interval=30s --timeout=5s --start-period=5s --retries=3 \
    CMD ["nc", "-z", "127.0.0.1", "8888"]
CMD ["tinyproxy", "-d", "-c", "/etc/tinyproxy/tinyproxy.conf"]
