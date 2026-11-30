using System;
using System.Collections.Generic;
using ResolveHub.Core.Models;

namespace ResolveHub.Core.DataStructures
{

    public class ComplaintMaxHeap
    {

        private readonly List<Complaint> _heap = new();

        public int Count => _heap.Count;

        public Complaint? Peek() => _heap.Count > 0 ? _heap[0] : null;

        public void Insert(Complaint complaint)
        {
            if (complaint is null) throw new ArgumentNullException(nameof(complaint));
            _heap.Add(complaint);
            SiftUp(_heap.Count - 1);
        }

        public Complaint ExtractMax()
        {
            if (_heap.Count == 0)
                throw new InvalidOperationException("Priority queue is empty.");

            Complaint max = _heap[0];

            int last = _heap.Count - 1;
            _heap[0] = _heap[last];
            _heap.RemoveAt(last);

            if (_heap.Count > 0) SiftDown(0);

            return max;
        }

        public void Rebuild()
        {

            for (int i = (_heap.Count / 2) - 1; i >= 0; i--)
                SiftDown(i);
        }

        public IReadOnlyList<Complaint> ToSortedList()
        {
            var snapshot = new List<Complaint>(_heap);
            snapshot.Sort((a, b) => b.Priority.CompareTo(a.Priority));
            return snapshot;
        }

        public IReadOnlyList<Complaint> All() => _heap.AsReadOnly();

        private void SiftUp(int i)
        {
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (_heap[i].Priority > _heap[parent].Priority)
                {
                    Swap(i, parent);
                    i = parent;
                }
                else break;
            }
        }

        private void SiftDown(int i)
        {
            int n = _heap.Count;
            while (true)
            {
                int largest = i;
                int left    = 2 * i + 1;
                int right   = 2 * i + 2;

                if (left  < n && _heap[left].Priority  > _heap[largest].Priority) largest = left;
                if (right < n && _heap[right].Priority > _heap[largest].Priority) largest = right;

                if (largest == i) break;

                Swap(i, largest);
                i = largest;
            }
        }

        private void Swap(int a, int b)
        {
            (_heap[a], _heap[b]) = (_heap[b], _heap[a]);
        }
    }
}
