import json
from urllib.request import urlopen
from urllib.error import HTTPError

base = "http://127.0.0.1:5082"
with urlopen(base + "/api/status") as response:
    assert json.load(response) == {"service": "ServiceGrid", "state": "online"}
    request_id = response.headers["X-Request-ID"]
    assert request_id
try:
    urlopen(base + "/missing")
except HTTPError as error:
    assert error.code == 404
    assert error.headers.get_content_type() == "application/problem+json"
    problem = json.load(error)
    assert problem["code"] == "not_found"
    assert problem["traceId"] == error.headers["X-Request-ID"] != request_id
else:
    raise AssertionError("Expected ProblemDetails")
