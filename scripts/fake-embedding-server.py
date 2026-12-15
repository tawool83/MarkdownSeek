"""Ollama 흉내를 내는 가짜 임베딩 서버. smoke-test.ps1 -Semantic이 쓴다. 실제 모델은 부르지 않는다.

    python -I scripts/fake-embedding-server.py 18435 [요청 기록 파일]

GET /api/tags는 Ollama처럼 capabilities가 붙은 모델 목록을 준다(임베딩 모델 fake-embed, 채팅 모델 fake-chat).
GET /v1/models는 OpenAI 호환 목록, POST /v1/embeddings는 글의 낱말을 해시해 만든 64차원 벡터를 준다.
같은 낱말이 많을수록 벡터가 가까워지므로 뜻 검색의 흐름(색인 → 검색 → 합치기)을 끝까지 확인할 수 있다.
fake-embed가 아닌 모델에는 Ollama처럼 404를 돌려준다.
받은 요청은 메서드, 경로, 입력 수만 기록한다(글 내용은 남기지 않는다). 127.0.0.1에서만 듣는다.
"""
import json
import re
import sys
import zlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 18435
LOG = sys.argv[2] if len(sys.argv) > 2 else None
MODEL = 'fake-embed'
DIMS = 64
WORD = re.compile(r'\w+', re.UNICODE)


def vector(text):
    values = [0.0] * DIMS
    for word in WORD.findall(text.lower()):
        values[zlib.crc32(word.encode('utf-8')) % DIMS] += 1.0
    values[0] += 0.01
    return values


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def record(self, inputs=None):
        if not LOG:
            return
        with open(LOG, 'a', encoding='utf-8') as f:
            f.write(json.dumps({'method': self.command, 'path': self.path, 'inputs': inputs}) + '\n')

    def reply(self, status, payload):
        data = json.dumps(payload).encode()
        self.send_response(status)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        self.record()
        if self.path == '/api/tags':
            self.reply(200, {'models': [
                {'name': MODEL + ':latest', 'model': MODEL + ':latest', 'capabilities': ['embedding']},
                {'name': 'fake-chat:latest', 'model': 'fake-chat:latest', 'capabilities': ['completion']},
            ]})
        elif self.path == '/v1/models':
            self.reply(200, {'object': 'list', 'data': [{'id': MODEL, 'object': 'model'}, {'id': 'fake-chat', 'object': 'model'}]})
        else:
            self.reply(404, {'error': 'not found'})

    def do_POST(self):
        body = json.loads(self.rfile.read(int(self.headers.get('Content-Length', 0))) or b'{}')
        inputs = body.get('input')
        if isinstance(inputs, str):
            inputs = [inputs]
        self.record(len(inputs or []))
        if self.path != '/v1/embeddings':
            self.reply(404, {'error': 'not found'})
            return
        if (body.get('model') or '').split(':')[0] != MODEL:
            self.reply(404, {'error': 'model "%s" not found, try pulling it first' % body.get('model')})
            return
        self.reply(200, {'object': 'list', 'model': MODEL, 'data': [
            {'object': 'embedding', 'index': i, 'embedding': vector(text)} for i, text in enumerate(inputs or [])
        ]})


if __name__ == '__main__':
    ThreadingHTTPServer(('127.0.0.1', PORT), Handler).serve_forever()
