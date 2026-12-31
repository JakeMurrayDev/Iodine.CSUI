"""Restarts what a CI run lost for want of a runner: python3 -I eng/rerun-dropped.py <run> <attempt> [--dry-run].

GitHub cancels a job that waited a quarter of an hour or more for a runner, which is how Macs go missing, and the run
fails though nothing in it did. Such a job names no runner and has no steps. This starts those jobs again, and the ones
that waited for them, unless
- another job really failed, which starting again would only hide,
- the run was cancelled, by a newer one or by a person: its waiting jobs look the same, but the run doesn't end as a failure,
- it has had its attempts, or
- it isn't the newest of its branch or pull request, or that pull request is closed: ci.yml keeps one run going for each,
  so an old one started again would cancel the newer.

.github/workflows/rerun-dropped.yml runs this for every CI run that fails. By hand, --dry-run says what it would do about
any attempt of any run.
"""
import json
import subprocess
import sys
import urllib.parse

ATTEMPTS = 5


def dropped(job):
    return job["conclusion"] == "cancelled" and not job["runner_name"] and not job["steps"]


def why_leave(run, jobs):
    """Why how the attempt ended gives no reason to start it again, or None."""
    if run["conclusion"] != "failure":
        return f"it ended as {run['conclusion'] or run['status']}"
    others = [j["name"] for j in jobs if j["conclusion"] not in ("success", "skipped", "neutral") and not dropped(j)]
    if others:
        return "these failed with a runner: " + ", ".join(others)
    if not any(map(dropped, jobs)):
        return "every job got a runner"
    if run["run_attempt"] >= ATTEMPTS:
        return f"it has had its {ATTEMPTS} attempts"
    return None


def group(run):
    """What ci.yml's concurrency groups tell apart: pull requests, and branches for pushes and manual runs."""
    return run["event"] == "pull_request", run["head_branch"], (run["head_repository"] or {}).get("id")


def overtaken_by(run, now, runs, pulls):
    """What has happened since that the run would get in the way of, or None."""
    if now["status"] != "completed" or now["run_attempt"] != run["run_attempt"]:
        return "it was started again already"
    newest = max((r for r in [run, *runs] if group(r) == group(run)), key=lambda r: r["run_number"])
    if newest["id"] != run["id"]:
        return f"run {newest['id']} is newer"
    if run["event"] == "pull_request" and all(p["head"]["sha"] != run["head_sha"] for p in pulls):
        return "its pull request is closed or has newer commits"
    return None


def api(path):
    """GitHub's answer. gh fills in the repository, from GH_REPO or from the checkout it runs in."""
    return json.loads(subprocess.run(["gh", "api", "repos/{owner}/{repo}/" + path], check=True, stdout=subprocess.PIPE).stdout)


def main(number, attempt, dry):
    run = api(f"actions/runs/{number}/attempts/{attempt}")
    jobs = api(f"actions/runs/{number}/attempts/{attempt}/jobs?per_page=100")["jobs"]
    why = why_leave(run, jobs)
    if why is None:
        branch, pulls = urllib.parse.quote(run["head_branch"], safe=""), []
        if run["event"] == "pull_request" and run["head_repository"]:
            pulls = api(f"pulls?state=open&head={run['head_repository']['owner']['login']}:{branch}")
        runs = api(f"actions/workflows/{run['workflow_id']}/runs?branch={branch}&per_page=100")["workflow_runs"]
        why = overtaken_by(run, api(f"actions/runs/{number}"), runs, pulls)
    if why:
        print(f"Run {number}, attempt {attempt}, is left alone: {why}.")
        return
    if not dry:
        subprocess.run(["gh", "run", "rerun", number, "--failed"], check=True)
    lost = ", ".join(j["name"] for j in jobs if dropped(j))
    print(f"Run {number}, attempt {attempt}, {'would be' if dry else 'was'} started again: no runner took {lost}.")


if __name__ == "__main__":
    arguments = [a for a in sys.argv[1:] if a != "--dry-run"]
    if len(arguments) != 2 or not all(a.isdecimal() for a in arguments):
        sys.exit(__doc__)
    main(*arguments, "--dry-run" in sys.argv)
