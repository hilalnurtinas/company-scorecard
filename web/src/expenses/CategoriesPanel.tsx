// Kategoriler paneli — spec 0019 Req 5; UX "Kategoriler paneli" (mockup 0019 #kategoriler-*). Ad
// kuralı ve benzersizlik sunucuda; mesajlar sunucudan.
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import type { ExpenseCategory } from '../api/client';
import {
  createCategory,
  deleteCategory,
  listCategories,
  renameCategory,
  SAVE_ERROR_MESSAGE,
  type Outcome,
} from './useExpenses';

interface CategoriesPanelProps {
  canEdit: boolean;
  onClose: () => void;
  /** Kategori eklenince, adı değişince ya da silinince liste ve form seçenekleri yenilenir. */
  onChanged: () => void;
}

function usage(category: ExpenseCategory): string {
  if (category.expenseCount > 0) return `${String(category.expenseCount)} gider`;
  if (category.recurrenceCount > 0) return `${String(category.recurrenceCount)} tekrar`;
  return 'gider yok';
}

function messageOf<T>(result: Outcome<T>): string | undefined {
  if (result.kind === 'ok') return undefined;
  if (result.kind === 'invalid')
    return [...Object.values(result.fields).flat(), ...result.other].join(' ');
  if (result.kind === 'conflict') return result.message;
  return SAVE_ERROR_MESSAGE;
}

export function CategoriesPanel({ canEdit, onClose, onChanged }: CategoriesPanelProps) {
  const [categories, setCategories] = useState<ExpenseCategory[] | undefined>(undefined);
  const [loadFailed, setLoadFailed] = useState(false);
  const [newName, setNewName] = useState('');
  const [addError, setAddError] = useState<string | undefined>(undefined);
  const [alert, setAlert] = useState<string | undefined>(undefined);
  const [renaming, setRenaming] = useState<{ id: string; name: string } | undefined>(undefined);
  const [renameError, setRenameError] = useState<string | undefined>(undefined);
  const headingRef = useRef<HTMLHeadingElement>(null);

  const load = useCallback(() => {
    void listCategories().then((result) => {
      if (result.kind === 'ok') {
        setCategories(result.value);
        setLoadFailed(false);
      } else setLoadFailed(true);
    });
  }, []);

  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, []);

  useEffect(() => {
    load();
  }, [load]);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [onClose]);

  async function run<T>(request: Promise<Outcome<T>>, onError: (message: string) => void) {
    const result = await request;
    const message = messageOf(result);
    if (message === undefined) {
      load();
      onChanged();
      return true;
    }
    onError(message);
    return false;
  }

  return (
    <aside className="cs-panel" aria-label="Kategoriler">
      <div className="cs-panel-head">
        <h3 ref={headingRef} tabIndex={-1}>
          Kategoriler
        </h3>
        <button className="cs-x" type="button" aria-label="Paneli kapat" onClick={onClose}>
          ×
        </button>
      </div>
      {alert !== undefined && (
        <div className="cs-alert cs-alert-danger" role="alert">
          {alert}
        </div>
      )}
      {loadFailed && (
        <div className="cs-alert cs-alert-danger" role="alert">
          <span>Kategoriler yüklenemedi.</span>
          <button className="sk-btn" type="button" onClick={load}>
            Yeniden dene
          </button>
        </div>
      )}
      {categories === undefined && !loadFailed && (
        <div aria-busy="true" aria-label="Kategoriler yükleniyor">
          <div className="sk-skeleton" />
          <div className="sk-skeleton" />
        </div>
      )}
      {categories !== undefined && (
        <ul className="gd-cats" aria-label="Kategoriler">
          {categories.map((category) =>
            renaming?.id === category.id ? (
              <li key={category.id} className="gd-cat-edit">
                <form
                  onSubmit={(event) => {
                    event.preventDefault();
                    setRenameError(undefined);
                    void run(renameCategory(category.id, renaming.name), setRenameError).then(
                      (ok) => {
                        if (ok) setRenaming(undefined);
                      },
                    );
                  }}
                >
                  <div className="fld">
                    <label htmlFor="category-rename">Kategori adı</label>
                    <input
                      id="category-rename"
                      value={renaming.name}
                      aria-invalid={renameError !== undefined ? true : undefined}
                      aria-describedby={
                        renameError !== undefined ? 'category-rename-error' : undefined
                      }
                      onChange={(event) => {
                        setRenaming({ id: category.id, name: event.target.value });
                      }}
                    />
                    {renameError !== undefined && (
                      <span className="cs-err" id="category-rename-error">
                        {renameError}
                      </span>
                    )}
                  </div>
                  <div className="cs-actions">
                    <button className="sk-btn sk-btn-primary" type="submit">
                      Kaydet
                    </button>
                    <button
                      className="sk-btn"
                      type="button"
                      onClick={() => {
                        setRenaming(undefined);
                      }}
                    >
                      Vazgeç
                    </button>
                  </div>
                </form>
              </li>
            ) : (
              <li key={category.id}>
                <span className="gd-cat-name">
                  {category.name}
                  <span className="cs-hint">{usage(category)}</span>
                </span>
                {canEdit && (
                  <span className="gd-row-actions">
                    <button
                      className="gd-btn-sm"
                      type="button"
                      aria-label={`${category.name} kategorisini yeniden adlandır`}
                      onClick={() => {
                        setAlert(undefined);
                        setRenameError(undefined);
                        setRenaming({ id: category.id, name: category.name });
                      }}
                    >
                      Yeniden adlandır
                    </button>
                    <button
                      className="gd-btn-sm gd-btn-danger"
                      type="button"
                      aria-label={`${category.name} kategorisini sil`}
                      onClick={() => {
                        setAlert(undefined);
                        void run(deleteCategory(category.id), setAlert);
                      }}
                    >
                      Sil
                    </button>
                  </span>
                )}
              </li>
            ),
          )}
        </ul>
      )}
      {canEdit && (
        <form
          onSubmit={(event) => {
            event.preventDefault();
            setAddError(undefined);
            void run(createCategory(newName), setAddError).then((ok) => {
              if (ok) setNewName('');
            });
          }}
        >
          <div className="fld">
            <label htmlFor="category-new">Yeni kategori</label>
            <input
              id="category-new"
              value={newName}
              aria-invalid={addError !== undefined ? true : undefined}
              aria-describedby={addError !== undefined ? 'category-new-error' : 'category-new-hint'}
              onChange={(event) => {
                setNewName(event.target.value);
              }}
            />
            {addError !== undefined ? (
              <span className="cs-err" id="category-new-error">
                {addError}
              </span>
            ) : (
              <span className="cs-hint" id="category-new-hint">
                En çok 60 karakter.
              </span>
            )}
          </div>
          <div className="cs-actions">
            <button className="sk-btn sk-btn-primary" type="submit">
              Kategori ekle
            </button>
          </div>
        </form>
      )}
    </aside>
  );
}
