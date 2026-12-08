interface Answering<Body, Answer> {
  (status: 200): { json: (body: Body, init?: { headers: Record<string, string> }) => Answer };
  untyped: (response: Response) => Answer;
}

export function answerOf<Body, Answer>(
  response: Answering<Body, Answer>,
  value: Body | Response,
  init?: { headers: Record<string, string> },
) {
  return value instanceof Response ? response.untyped(value) : response(200).json(value, init);
}

export function shaped<Value, Body>(value: Value | Response, body: (value: Value) => Body) {
  return value instanceof Response ? value : body(value);
}
