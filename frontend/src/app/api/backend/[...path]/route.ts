import { NextRequest, NextResponse } from "next/server";

const BACKEND_URL = (process.env.BACKEND_INTERNAL_URL || "http://localhost:8080").replace(/\/$/, "");

async function proxyRequest(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
  const { path } = await context.params;
  const targetPath = path.join("/");
  const search = request.nextUrl.search;
  const targetUrl = `${BACKEND_URL}/${targetPath}${search}`;

  const headers = new Headers();
  const forwardHeaders = [
    "content-type",
    "cookie",
    "authorization",
    "x-sucursal-id",
    "x-forwarded-for",
    "user-agent",
    "accept",
  ];
  for (const name of forwardHeaders) {
    const val = request.headers.get(name);
    if (val) headers.set(name, val);
  }

  const init: RequestInit = {
    method: request.method,
    headers,
    redirect: "manual",
  };

  if (!["GET", "HEAD"].includes(request.method)) {
    const arrayBuffer = await request.arrayBuffer();
    if (arrayBuffer.byteLength > 0) {
      init.body = arrayBuffer;
    }
  }

  try {
    const upstream = await fetch(targetUrl, init);
    const responseHeaders = new Headers();

    const contentType = upstream.headers.get("content-type");
    if (contentType) responseHeaders.set("content-type", contentType);

    // Propagar todas las cookies Set-Cookie (fdm_access_token y fdm_refresh_token) como First-Party
    const setCookies =
      typeof upstream.headers.getSetCookie === "function"
        ? upstream.headers.getSetCookie()
        : [];

    for (const cookie of setCookies) {
      responseHeaders.append("set-cookie", cookie);
    }

    const body = await upstream.arrayBuffer();
    return new NextResponse(body, {
      status: upstream.status,
      headers: responseHeaders,
    });
  } catch {
    return NextResponse.json(
      {
        code: "BACKEND_UNREACHABLE",
        message: "El servidor backend está iniciando o no está disponible temporalmente. Reintenta en unos segundos.",
      },
      { status: 503 }
    );
  }
}

export const GET = proxyRequest;
export const POST = proxyRequest;
export const PUT = proxyRequest;
export const PATCH = proxyRequest;
export const DELETE = proxyRequest;
