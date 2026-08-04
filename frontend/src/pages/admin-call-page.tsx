import { FormEvent, useState } from "react";

type CallStatus = "Queued" | "Calling" | "Connected" | "Completed" | "Failed";

type CallRecord = {
  id: number;
  phoneNumber: string;
  extension: string;
  status: CallStatus;
  startedAt: string;
};

const agentExtensions = [
  { value: "1001", label: "1001 - Agent 1" },
];

function getStatusClasses(status: CallStatus) {
  switch (status) {
    case "Connected":
      return "bg-green-100 text-green-700";
    case "Completed":
      return "bg-blue-100 text-blue-700";
    case "Calling":
      return "bg-amber-100 text-amber-700";
    case "Failed":
      return "bg-red-100 text-red-700";
    default:
      return "bg-slate-100 text-slate-700";
  }
}

function AdminCallPage() {
  const [phoneNumber, setPhoneNumber] = useState("");
  const [extension, setExtension] = useState("1001");
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [error, setError] = useState("");

  const [calls, setCalls] = useState<CallRecord[]>([
    {
      id: 1,
      phoneNumber: "+386 40 123 456",
      extension: "1001",
      status: "Completed",
      startedAt: "04. 08. 2026, 08:20",
    },
  ]);

  async function handleStartCall(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError("");

    const cleanedPhoneNumber = phoneNumber.trim();

    if (!cleanedPhoneNumber) {
      setError("Enter a phone number.");
      return;
    }

    setIsSubmitting(true);

    try {
      // Replace this temporary section with your real API request:

      const response = await fetch("/api/calls/start", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
        },
        body: JSON.stringify({
          phoneNumber: cleanedPhoneNumber,
          extension,
        }),
      });

      if (!response.ok) {
        throw new Error("Could not start the call.");
      }

      const data = await response.json();

      await new Promise((resolve) => setTimeout(resolve, 600));

      const newCall: CallRecord = {
        id: Date.now(),
        phoneNumber: cleanedPhoneNumber,
        extension,
        status: "Calling",
        startedAt: new Intl.DateTimeFormat("sl-SI", {
          dateStyle: "short",
          timeStyle: "short",
        }).format(new Date()),
      };

      setCalls((currentCalls) => [newCall, ...currentCalls]);
      setPhoneNumber("");
    } catch (requestError) {
      setError(
        requestError instanceof Error
          ? requestError.message
          : "An unexpected error occurred.",
      );
    } finally {
      setIsSubmitting(false);
    }
  }

  return (
    <div className="min-h-full bg-slate-50 p-6 lg:p-8">
      <div className="mx-auto max-w-7xl space-y-6">
        <div>
          <h1 className="text-2xl font-semibold text-slate-900">
            Call management
          </h1>

          <p className="mt-1 text-sm text-slate-500">
            Start outbound calls and monitor their current status.
          </p>
        </div>

        <div className="grid gap-6 lg:grid-cols-[380px_1fr]">
          <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
            <div className="mb-6">
              <h2 className="text-lg font-semibold text-slate-900">
                Start a call
              </h2>

              <p className="mt-1 text-sm text-slate-500">
                Select an agent extension and enter the destination number.
              </p>
            </div>

            <form className="space-y-5" onSubmit={handleStartCall}>
              <div>
                <label
                  htmlFor="phoneNumber"
                  className="mb-2 block text-sm font-medium text-slate-700"
                >
                  Phone number
                </label>

                <input
                  id="phoneNumber"
                  type="tel"
                  value={phoneNumber}
                  onChange={(event) => setPhoneNumber(event.target.value)}
                  placeholder="+386 40 123 456"
                  autoComplete="tel"
                  className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2.5 text-sm text-slate-900 outline-none transition placeholder:text-slate-400 focus:border-blue-500 focus:ring-4 focus:ring-blue-100"
                />
              </div>

              <div>
                <label
                  htmlFor="extension"
                  className="mb-2 block text-sm font-medium text-slate-700"
                >
                  Agent extension
                </label>

                <select
                  id="extension"
                  value={extension}
                  onChange={(event) => setExtension(event.target.value)}
                  className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2.5 text-sm text-slate-900 outline-none transition focus:border-blue-500 focus:ring-4 focus:ring-blue-100"
                >
                  {agentExtensions.map((agent) => (
                    <option key={agent.value} value={agent.value}>
                      {agent.label}
                    </option>
                  ))}
                </select>
              </div>

              {error && (
                <div
                  role="alert"
                  className="rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700"
                >
                  {error}
                </div>
              )}

              <button
                type="submit"
                disabled={isSubmitting}
                className="inline-flex w-full items-center justify-center rounded-lg bg-blue-600 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-blue-700 focus:outline-none focus:ring-4 focus:ring-blue-200 disabled:cursor-not-allowed disabled:opacity-60"
              >
                {isSubmitting ? "Starting call..." : "Start call"}
              </button>
            </form>
          </section>

          <section className="overflow-hidden rounded-xl border border-slate-200 bg-white shadow-sm">
            <div className="border-b border-slate-200 px-6 py-5">
              <h2 className="text-lg font-semibold text-slate-900">
                Recent calls
              </h2>

              <p className="mt-1 text-sm text-slate-500">
                Latest outbound calls started by agents.
              </p>
            </div>

            <div className="overflow-x-auto">
              <table className="min-w-full divide-y divide-slate-200">
                <thead className="bg-slate-50">
                  <tr>
                    <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-slate-500">
                      Phone number
                    </th>
                    <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-slate-500">
                      Extension
                    </th>
                    <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-slate-500">
                      Status
                    </th>
                    <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-slate-500">
                      Started
                    </th>
                  </tr>
                </thead>

                <tbody className="divide-y divide-slate-100 bg-white">
                  {calls.length === 0 ? (
                    <tr>
                      <td
                        colSpan={4}
                        className="px-6 py-12 text-center text-sm text-slate-500"
                      >
                        No calls have been started yet.
                      </td>
                    </tr>
                  ) : (
                    calls.map((call) => (
                      <tr
                        key={call.id}
                        className="transition hover:bg-slate-50"
                      >
                        <td className="whitespace-nowrap px-6 py-4 text-sm font-medium text-slate-900">
                          {call.phoneNumber}
                        </td>

                        <td className="whitespace-nowrap px-6 py-4 text-sm text-slate-600">
                          {call.extension}
                        </td>

                        <td className="whitespace-nowrap px-6 py-4">
                          <span
                            className={`inline-flex rounded-full px-2.5 py-1 text-xs font-semibold ${getStatusClasses(
                              call.status,
                            )}`}
                          >
                            {call.status}
                          </span>
                        </td>

                        <td className="whitespace-nowrap px-6 py-4 text-sm text-slate-500">
                          {call.startedAt}
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </section>
        </div>
      </div>
    </div>
  );
}

export { AdminCallPage };