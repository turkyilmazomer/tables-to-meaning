#!/usr/bin/env python3
"""Concurrent Explore sessions against a running instance; prints how long each phase took.

Each simulated user: creates a session from a sample, waits for the pipeline, runs Auto mode (steps 1-4), waits for
the knowledge graph, and asks one ready-made question (precomputed: no model call). Standard library only.

    python3 scripts/loadtest.py --base http://localhost:8080 --users 5 --sample chinook

The server limits sessions per client address (RateLimits:SessionsPerMinute, 5 by default); raise it on the instance
under test for the duration of the run, or the script waits for the Retry-After the server sends. Watch CPU and memory
next to it (docker stats, or the host's metrics page).
"""

import argparse
import json
import statistics
import sys
import threading
import time
import urllib.error
import urllib.request

POLL_SECONDS = 0.5
TIMEOUT_SECONDS = 600


def call(base, method, path, body=None):
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(base + path, data=data, method=method, headers={'Content-Type': 'application/json', 'Accept': 'application/json'})
    while True:
        try:
            with urllib.request.urlopen(request, timeout=120) as response:
                return json.loads(response.read() or b'null')
        except urllib.error.HTTPError as error:
            if error.code == 429:
                time.sleep(float(error.headers.get('Retry-After', '5')))
                continue
            raise


def wait(check):
    deadline = time.monotonic() + TIMEOUT_SECONDS
    while time.monotonic() < deadline:
        if check():
            return
        time.sleep(POLL_SECONDS)
    raise TimeoutError('gave up waiting')


def user(base, sample, question_id, results, index):
    timings = {}
    try:
        start = time.monotonic()
        session = call(base, 'POST', '/api/sessions', {'sampleId': sample})['sessionId']
        timings['create'] = time.monotonic() - start

        start = time.monotonic()
        wait(lambda: call(base, 'GET', f'/api/sessions/{session}')['pipelineStatus'] in ('completed', 'failed'))
        timings['pipeline'] = time.monotonic() - start

        start = time.monotonic()
        call(base, 'POST', f'/api/sessions/{session}/auto')
        timings['auto'] = time.monotonic() - start

        start = time.monotonic()
        wait(lambda: call(base, 'GET', f'/api/sessions/{session}/knowledge-graph')['status'] in ('completed', 'failed'))
        timings['knowledge graph'] = time.monotonic() - start

        if question_id:
            start = time.monotonic()
            call(base, 'POST', f'/api/sessions/{session}/query', {'questionId': question_id, 'ablation': True})
            timings['question'] = time.monotonic() - start
        results[index] = timings
    except Exception as error:  # report and keep the other users going
        results[index] = {'error': str(error)}


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--base', default='http://localhost:8080')
    parser.add_argument('--users', type=int, default=5)
    parser.add_argument('--sample', default='chinook')
    parser.add_argument('--question', default=None, help='ready-made question id (default: the first of the sample)')
    args = parser.parse_args()

    base = args.base.rstrip('/')
    question = args.question or first_question(base, args.sample)

    results = [None] * args.users
    started = time.monotonic()
    threads = [threading.Thread(target=user, args=(base, args.sample, question, results, index)) for index in range(args.users)]
    for thread in threads:
        thread.start()
    for thread in threads:
        thread.join()
    wall = time.monotonic() - started

    failures = [result['error'] for result in results if 'error' in result]
    print(f'users {args.users}, sample {args.sample}, wall time {wall:.1f} s, failures {len(failures)}')
    for failure in failures:
        print(f'  failed: {failure}')
    phases = ['create', 'pipeline', 'auto', 'knowledge graph', 'question']
    print(f'{"phase":<16}{"median s":>10}{"max s":>10}')
    for phase in phases:
        values = [result[phase] for result in results if phase in result]
        if values:
            print(f'{phase:<16}{statistics.median(values):>10.2f}{max(values):>10.2f}')
    return 1 if failures else 0


def first_question(base, sample):
    """The first ready-made question, read from a throwaway session once step 4 is done."""
    session = call(base, 'POST', '/api/sessions', {'sampleId': sample})['sessionId']
    wait(lambda: call(base, 'GET', f'/api/sessions/{session}')['pipelineStatus'] in ('completed', 'failed'))
    call(base, 'POST', f'/api/sessions/{session}/auto')
    questions = call(base, 'GET', f'/api/sessions/{session}/questions')['questions']
    return questions[0]['id'] if questions else None


if __name__ == '__main__':
    sys.exit(main())
