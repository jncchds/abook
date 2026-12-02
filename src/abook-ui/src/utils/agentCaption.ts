import { enumLabel, type TFunction } from '../i18n'

/** Run roles with a caption of their own (`run.caption.*`); any other role is shown by its name. */
const CAPTIONS = ['StoryBibleAgent', 'CharactersAgent', 'PlotThreadsAgent', 'Planner', 'ChaptersAgent', 'Writer', 'Editor',
  'ContinuityChecker', 'Embedder', 'IllustrationPlanner', 'Illustrator', 'BookChat', 'ChapterSummarizer', 'Rewind'] as const

/** What the run is doing now, for the run banner and the Studio: "Writing Ch. 3…", "Summarizing Ch. 2…". */
export function agentCaption(t: TFunction, role: string | undefined, state: string | undefined, chapterNum: number | null): string {
  if (state === 'WaitingForInput') return t('run.waiting')
  const ch = chapterNum ? t('run.chapterSuffix', { n: chapterNum }) : ''
  const known = CAPTIONS.find(r => r === role)
  return known ? t(`run.caption.${known}`, { ch }) : t('run.generic', { role: enumLabel(t, 'agentRole', role) || t('run.agent') })
}
