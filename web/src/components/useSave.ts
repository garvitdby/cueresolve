import { useMutation, useQueryClient, type QueryKey } from '@tanstack/react-query'
import { failure } from '../api/organizations'

/**
 * Saves, loads what the key names again, and closes.
 * @param basis what the form chooses from, which is loaded again too when saving was refused
 */
export function useSave(
  queryKey: QueryKey,
  onClose: () => void,
  save: () => Promise<{ response: Response; error?: unknown }>,
  basis?: QueryKey,
) {
  const queryClient = useQueryClient()
  const reload = () => queryClient.invalidateQueries({ queryKey })
  const mutation = useMutation({
    mutationFn: async () => {
      const { response, error } = await save()
      if (!response.ok) throw failure(error, 'This was not saved. Please try again.')
    },
    onSuccess: async () => {
      await reload()
      onClose()
    },
  })
  // Closing while it is being saved would let the answer close the next form.
  const close = () => {
    if (mutation.isPending) return
    // What was refused may be about something that changed meanwhile.
    if (mutation.isError) {
      void reload()
      if (basis) void queryClient.invalidateQueries({ queryKey: basis, exact: true })
    }
    onClose()
  }
  return { ...mutation, close }
}
