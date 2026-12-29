import { useTranslation } from 'react-i18next';
import { RouteLink } from '../../shared/ui/RouteLink';
import { type LibraryStack, useLibraryStacks } from './library';
import { StackFace } from './StackFace';

export function LibraryStacks() {
  return (
    <ul className="grid grid-cols-3 gap-4 pr-2 max-zoomed:grid-cols-1">
      {useLibraryStacks().map((stack) => (
        <li key={stack.shelf}>
          <StackLink stack={stack} />
        </li>
      ))}
    </ul>
  );
}

function StackLink({ stack }: { stack: LibraryStack }) {
  const { t } = useTranslation();
  const name = t(stack.name);
  return (
    <RouteLink
      to={stack.to}
      aria-label={t(stack.label, { name, count: stack.count })}
      look={() => 'flex w-full flex-col gap-2 outline-none'}
      face={(state) => (
        <StackFace
          name={name}
          total={stack.counted && t('library.total', { total: stack.count })}
          empty={stack.empty}
          covers={stack.covers}
          blurred={stack.blurred}
          fresh={stack.fresh}
          state={state}
        />
      )}
    />
  );
}
