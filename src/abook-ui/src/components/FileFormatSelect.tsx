import type { TelegramFileFormat } from '../api'

const FORMATS: TelegramFileFormat[] = ['html', 'epub', 'fb2']

/** The format Telegram chats get chapter and book files in. */
export default function FileFormatSelect({ value, onChange }: { value: TelegramFileFormat; onChange: (format: TelegramFileFormat) => void }) {
  return (
    <select value={value} onChange={e => onChange(e.target.value as TelegramFileFormat)}>
      {FORMATS.map(f => <option key={f} value={f}>{f.toUpperCase()}</option>)}
    </select>
  )
}
