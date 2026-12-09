interface Answering<Status extends number, Body, Answer> {
  (status: Status): { json: (body: Body, init?: { headers: Record<string, string> }) => Answer };
  untyped: (response: Response) => Answer;
}

interface Answered<Status extends number> {
  status?: Status;
  headers?: Record<string, string>;
}

export function answerOf<Body, Answer, Status extends number = 200>(
  response: Answering<NoInfer<Status>, Body, Answer>,
  value: Body | Response,
  { status = 200 as Status, headers }: Answered<Status> = {},
) {
  if (value instanceof Response) return response.untyped(value);
  return response(status).json(value, headers && { headers });
}

export function shaped<Value, Body>(value: Value | Response, body: (value: Value) => Body) {
  return value instanceof Response ? value : body(value);
}
