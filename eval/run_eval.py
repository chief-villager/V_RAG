#!/usr/bin/env python3
"""Run a fixed set of questions against /api/ask and check each answer.

Usage:
    python3 eval/run_eval.py                       # uses eval/questions.json, http://localhost:5165
    python3 eval/run_eval.py --url http://localhost:5199 --questions my.json

The app must be running with the documents already loaded.
Exits with code 1 if any question fails, so it can gate a change.
See eval/questions.example.json for the file format.
"""
import argparse
import json
import re
import sys
import time
import urllib.error
import urllib.request
from datetime import datetime
from pathlib import Path

HERE = Path(__file__).resolve().parent


def ask(url, question, timeout):
    req = urllib.request.Request(
        url.rstrip("/") + "/api/ask",
        data=json.dumps({"question": question}).encode(),
        headers={"Content-Type": "application/json"},
    )
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
            return r.status, json.load(r)
    except urllib.error.HTTPError as e:
        try:
            return e.code, json.load(e)
        except json.JSONDecodeError:
            return e.code, {}


def check(case, status, body):
    """Return a list of failure reasons; empty means the question passed."""
    data = body.get("data") or {}
    answer = data.get("answer") or ""
    expect = case.get("expect", "answer")

    if expect == "no_answer":
        return [] if status == 404 else [f"expected 404 (no answer), got {status}"]

    if status != 200:
        return [f"expected 200, got {status}: {body.get('detail', '')}"]

    failures = []
    lowered = answer.lower()
    # Each entry must appear; an entry that is a list passes if any one of its options appears.
    for entry in case.get("must_contain", []):
        options = entry if isinstance(entry, list) else [entry]
        if not any(o.lower() in lowered for o in options):
            failures.append(f"answer missing {' / '.join(options)!r}")

    cited_numbers = {int(n) for n in re.findall(r"\[\s*(\d+)\s*\]", answer)}
    if not cited_numbers:
        failures.append("answer cites no sources")

    want_doc = case.get("must_cite")
    if want_doc:
        cited_docs = [s["documentName"] for s in data.get("sources", []) if s["number"] in cited_numbers]
        if not any(want_doc.lower() in d.lower() for d in cited_docs):
            failures.append(f"no cited source from {want_doc!r} (cited: {cited_docs or 'none'})")

    return failures


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--url", default="http://localhost:5165", help="base URL of the running app")
    p.add_argument("--questions", default=str(HERE / "questions.json"), help="questions file")
    p.add_argument("--timeout", type=int, default=300, help="seconds to wait per question")
    args = p.parse_args()

    qpath = Path(args.questions)
    if not qpath.exists():
        sys.exit(f"{qpath} not found. Copy eval/questions.example.json to eval/questions.json and write your own questions.")
    cases = json.loads(qpath.read_text())

    results, passed = [], 0
    for i, case in enumerate(cases, 1):
        start = time.time()
        try:
            status, body = ask(args.url, case["question"], args.timeout)
        except urllib.error.URLError as e:
            sys.exit(f"Could not reach {args.url}: {e.reason}. Is the app running?")
        secs = round(time.time() - start, 1)
        failures = check(case, status, body)
        passed += not failures

        mark = "PASS" if not failures else "FAIL"
        print(f"{i:>2}. {mark}  {secs:>5}s  {case['question']}")
        for f in failures:
            print(f"           - {f}")

        data = body.get("data") or {}
        results.append({
            "question": case["question"],
            "passed": not failures,
            "failures": failures,
            "status": status,
            "seconds": secs,
            "answer": data.get("answer") or body.get("detail"),
            "sources": [
                {"number": s["number"], "document": s["documentName"], "page": s.get("pageNumber"), "score": round(s["score"], 3)}
                for s in data.get("sources", [])
            ],
        })

    print(f"\n{passed}/{len(cases)} passed")

    out_dir = HERE / "results"
    out_dir.mkdir(exist_ok=True)
    out_file = out_dir / f"{datetime.now():%Y%m%d-%H%M%S}.json"
    out_file.write_text(json.dumps(results, indent=2))
    print(f"Full results: {out_file.relative_to(HERE.parent)}")

    sys.exit(0 if passed == len(cases) else 1)


if __name__ == "__main__":
    main()
