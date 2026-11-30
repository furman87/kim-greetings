const dateFormat = new Intl.DateTimeFormat(undefined, {
    month: 'short',
    day: 'numeric',
    year: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
    timeZoneName: 'short'
});

for (const time of document.querySelectorAll('time[data-local-time]')) {
    const date = new Date(time.dateTime);
    if (!Number.isNaN(date.getTime())) {
        time.textContent = dateFormat.format(date);
    }
}
