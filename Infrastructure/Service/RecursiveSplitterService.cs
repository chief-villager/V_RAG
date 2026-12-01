using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using RAG.Application.Interfaces;
using RAG.Domain;

namespace RAG.Infrastructure.Service
{
    public class RecursiveSplitterService(IOptions<RagConfig> options) : IRecursiveSplitterService
    {
        private readonly RagConfig config = options.Value;

        // Try the "biggest" natural boundary first, fall back to smaller ones.
        private static readonly string[] DefaultSeparators = ["\n\n", "\n", " ", ""];


         // Split on the first separator present; any piece still too big is
        // split again with the next (smaller) separator — that's the recursion.
        private static List<string> SplitCore( string text, int chunksize, string[] seperators)
        {
            if (text.Length <= chunksize)
            {
                return [text];
            }
            var sep = seperators.FirstOrDefault(s => text.Contains(s, StringComparison.OrdinalIgnoreCase) || s == "");
            if (sep == "")
            {
               return [.. text.Chunk(chunksize).Select(c => new string(c))];
            }
            var smaller = seperators[(Array.IndexOf(seperators, sep) + 1)..];
            var chunks = new List<string>();
            var currentChunk = "";
            foreach ( var piece in text.Split(sep))
            {
                
                var candidateChunk = currentChunk.Length > 0 ? currentChunk + sep + piece : piece;
                if (candidateChunk.Length <= chunksize)
                {
                    currentChunk = candidateChunk;
                    continue;
                }

                 if (currentChunk.Length > 0)
                {
                    chunks.Add(currentChunk);
                }
                if(piece.Length > chunksize)
                {
                    chunks.AddRange(SplitCore(piece, chunksize, smaller));
                    currentChunk = "";
                }
                else
                {
                    currentChunk = piece;
                }
            }

            // Flush whatever is left over after the last separator — without this the
            // tail of every oversized block (and the end of the document) is dropped.
            if (currentChunk.Length > 0)
            {
                chunks.Add(currentChunk);
            }
            return chunks;

           
        }

        public List<string> Split(string text)
        {
           var chunksize = config.ChunkSize;
           var overlap = config.ChunkOverlap;
           var chunks = SplitCore(text, chunksize, DefaultSeparators).Select(c => c.Trim()).Where(c => !string.IsNullOrEmpty(c)).ToList();
           if (overlap <= 0 || chunks.Count < 2)
           {
                return chunks;
           }
           //prepend tail of the previous chunk to context isn't lost
           var result = new List<string> {
                chunks[0]
           };

           for (int i = 1; i < chunks.Count; i++)
           {
                var previousChunk = result[i - 1];
                var currentChunk = chunks[i];
                var overlapText = previousChunk.Length > overlap ? previousChunk.Substring(previousChunk.Length - overlap) : previousChunk;
                result.Add(overlapText + currentChunk);
           }
              return result;
        }
    }
    
}